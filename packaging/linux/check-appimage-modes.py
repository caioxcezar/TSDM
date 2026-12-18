#!/usr/bin/env python3
"""Verify directory and file modes stored in an AppImage's SquashFS 4.0 payload."""
import ctypes
import ctypes.util
import lzma
import struct
import sys
import zlib

SQUASHFS_MAGIC = 0x73717368
METADATA_BLOCK_SIZE = 8192
SUPERBLOCK_FMT = "<IIIIIHHHHHHQQQQQQQQ"
SUPERBLOCK_SIZE = struct.calcsize(SUPERBLOCK_FMT)
INODE_HEADER_FMT = "<HHHHII"
DIR_INODE_FMT = "<IIHHI"
LDIR_INODE_FMT = "<IIIIHHI"
DIR_HEADER_FMT = "<III"
DIR_ENTRY_FMT = "<HhHH"

EXECUTABLES = {
    "squashfs-root/AppRun",
    "squashfs-root/usr/lib/tsdm/Tsdm.App",
    "squashfs-root/usr/lib/tsdm/createdump",
}


def load_zstd():
    lib_path = ctypes.util.find_library("zstd") or "libzstd.so.1"
    lib = ctypes.CDLL(lib_path)
    lib.ZSTD_decompress.argtypes = [
        ctypes.c_void_p,
        ctypes.c_size_t,
        ctypes.c_void_p,
        ctypes.c_size_t,
    ]
    lib.ZSTD_decompress.restype = ctypes.c_size_t
    lib.ZSTD_isError.argtypes = [ctypes.c_size_t]
    lib.ZSTD_isError.restype = ctypes.c_uint

    def decompress(data):
        out = ctypes.create_string_buffer(METADATA_BLOCK_SIZE)
        size = lib.ZSTD_decompress(out, METADATA_BLOCK_SIZE, data, len(data))
        if lib.ZSTD_isError(size):
            raise RuntimeError(f"ZSTD_decompress failed with code {size}")
        return out.raw[:size]

    return decompress


class SquashFsReader:
    def __init__(self, stream, base_offset):
        self.stream = stream
        self.base_offset = base_offset
        self.block_cache = {}

        stream.seek(base_offset)
        sb = struct.unpack(SUPERBLOCK_FMT, stream.read(SUPERBLOCK_SIZE))
        (
            magic,
            _inodes,
            _mkfs_time,
            _block_size,
            _fragments,
            compression,
            _block_log,
            _flags,
            _no_ids,
            major,
            minor,
            self.root_inode_ref,
            _bytes_used,
            _id_table_start,
            _xattr_id_table_start,
            self.inode_table_start,
            self.directory_table_start,
            _fragment_table_start,
            _lookup_table_start,
        ) = sb

        if magic != SQUASHFS_MAGIC or (major, minor) != (4, 0):
            raise RuntimeError(
                f"Expected SquashFS 4.0 at offset {base_offset}, got magic={magic:#x} v{major}.{minor}"
            )

        if compression == 1:
            self.decompress = zlib.decompress
        elif compression == 4:
            self.decompress = lzma.decompress
        elif compression == 6:
            self.decompress = load_zstd()
        else:
            raise RuntimeError(f"Unsupported SquashFS compression id {compression}")

    def _read_block(self, file_offset):
        cached = self.block_cache.get(file_offset)
        if cached is not None:
            return cached

        self.stream.seek(file_offset)
        header_bytes = self.stream.read(2)
        if len(header_bytes) != 2:
            raise RuntimeError(f"Unexpected EOF reading metadata header at {file_offset}")
        (header,) = struct.unpack("<H", header_bytes)
        size = header & 0x7FFF
        uncompressed = bool(header & 0x8000)
        raw = self.stream.read(size)
        if len(raw) != size:
            raise RuntimeError(f"Unexpected EOF reading metadata block at {file_offset}")
        data = raw if uncompressed else self.decompress(raw)
        next_offset = file_offset + 2 + size
        self.block_cache[file_offset] = (data, next_offset)
        return data, next_offset

    def read_metadata(self, table_start, block_offset, byte_offset, length):
        file_offset = self.base_offset + table_start + block_offset
        chunks = []
        remaining = length
        pos = byte_offset
        while remaining > 0:
            block, next_offset = self._read_block(file_offset)
            if pos >= len(block):
                pos -= len(block)
                file_offset = next_offset
                continue
            take = min(remaining, len(block) - pos)
            chunks.append(block[pos : pos + take])
            remaining -= take
            file_offset = next_offset
            pos = 0
        return b"".join(chunks)

    def read_inode(self, block_offset, byte_offset):
        header_size = struct.calcsize(INODE_HEADER_FMT)
        header = self.read_metadata(self.inode_table_start, block_offset, byte_offset, header_size)
        inode_type, mode, _uid, _gid, _mtime, _ino = struct.unpack(INODE_HEADER_FMT, header)
        extra_offset = byte_offset + header_size

        if inode_type == 1:  # basic directory
            body = self.read_metadata(
                self.inode_table_start,
                block_offset,
                extra_offset,
                struct.calcsize(DIR_INODE_FMT),
            )
            dir_block, _nlink, file_size, dir_offset, _parent = struct.unpack(DIR_INODE_FMT, body)
            return inode_type, mode, (dir_block, dir_offset, file_size)

        if inode_type == 8:  # extended directory
            body = self.read_metadata(
                self.inode_table_start,
                block_offset,
                extra_offset,
                struct.calcsize(LDIR_INODE_FMT),
            )
            _nlink, file_size, dir_block, _parent, _i_count, dir_offset, _xattr = struct.unpack(
                LDIR_INODE_FMT, body
            )
            return inode_type, mode, (dir_block, dir_offset, file_size)

        return inode_type, mode, None

    def iter_entries(self):
        root_block = self.root_inode_ref >> 16
        root_offset = self.root_inode_ref & 0xFFFF
        yield from self._walk("squashfs-root", root_block, root_offset)

    def _walk(self, path, block_offset, byte_offset):
        inode_type, mode, dir_info = self.read_inode(block_offset, byte_offset)
        yield path, inode_type, mode & 0o7777

        if dir_info is None:
            return

        dir_block, dir_offset, file_size = dir_info
        raw_size = max(0, file_size - 3)
        if raw_size == 0:
            return

        dir_data = self.read_metadata(self.directory_table_start, dir_block, dir_offset, raw_size)
        hdr_size = struct.calcsize(DIR_HEADER_FMT)
        ent_size = struct.calcsize(DIR_ENTRY_FMT)
        cursor = 0
        while cursor < raw_size:
            count_minus_1, start_block, _base_ino = struct.unpack_from(
                DIR_HEADER_FMT, dir_data, cursor
            )
            cursor += hdr_size
            for _ in range(count_minus_1 + 1):
                entry_offset, _ino_delta, _entry_type, name_size_minus_1 = struct.unpack_from(
                    DIR_ENTRY_FMT, dir_data, cursor
                )
                cursor += ent_size
                name_len = name_size_minus_1 + 1
                name = dir_data[cursor : cursor + name_len].decode("utf-8", errors="surrogateescape")
                cursor += name_len
                yield from self._walk(f"{path}/{name}", start_block, entry_offset)


def main():
    if len(sys.argv) != 3:
        sys.exit(f"Usage: {sys.argv[0]} /path/to/AppImage squashfs-offset")

    image_path = sys.argv[1]
    offset = int(sys.argv[2])
    checked = 0
    bad = 0
    seen_executables = set()

    with open(image_path, "rb") as stream:
        reader = SquashFsReader(stream, offset)
        for path, inode_type, mode in reader.iter_entries():
            if inode_type in (3, 10):  # symlinks
                continue

            if inode_type in (1, 8):  # directories
                expected = 0o755
            elif inode_type in (2, 9):  # regular files
                if path in EXECUTABLES:
                    expected = 0o755
                    seen_executables.add(path)
                else:
                    expected = 0o644
            else:
                print(f"{path} has unexpected inode type {inode_type}", file=sys.stderr)
                bad += 1
                checked += 1
                continue

            checked += 1
            if mode != expected:
                print(f"{path} has mode {mode:04o}, expected {expected:04o}", file=sys.stderr)
                bad += 1

    if not checked:
        sys.exit("SquashFS listed no entries")

    missing = sorted(EXECUTABLES - seen_executables)
    if missing:
        for path in missing:
            print(f"{path} missing from AppImage", file=sys.stderr)
        bad += len(missing)

    if bad:
        sys.exit(1)


if __name__ == "__main__":
    main()
