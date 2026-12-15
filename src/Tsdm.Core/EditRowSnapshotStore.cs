using System.Text;

namespace Tsdm.Core;

/// <summary>Spools typed originals separately so rendering can read display pages without decoding binary or other large values.</summary>
internal sealed class EditRowSnapshotStore : IDisposable
{
    private readonly record struct Row(int DisplayIndex, long Offset, IReadOnlyList<bool>? Unreadable);

    private readonly ResultRowStore _display;
    private readonly FileStream _values;
    private readonly BinaryReader _reader;
    private readonly BinaryWriter _writer;
    private readonly List<Row> _rows = [];

    public EditRowSnapshotStore(AppPaths paths, ResultRowStore display)
    {
        _display = display;
        _values = ResultRowStore.CreateTemporaryFile(ResultRowStore.StoreDirectories(paths), bufferSize: 64 * 1024);
        _reader = new BinaryReader(_values, Encoding.UTF8, leaveOpen: true);
        _writer = new BinaryWriter(_values, Encoding.UTF8, leaveOpen: true);
    }

    public int Count => _rows.Count;

    public void Append(EditRowSnapshot row) => _rows.Add(Write(row));

    public void Replace(int index, EditRowSnapshot row) => _rows[index] = Write(row);

    public void RemoveAt(int index) => _rows.RemoveAt(index);

    public IReadOnlyList<string?> ReadDisplay(int index) => _display.Read(_rows[index].DisplayIndex);

    public bool IsCellUnreadable(int index, int column) =>
        _rows[index].Unreadable is { } flags && column < flags.Count && flags[column];

    public EditRowSnapshot Read(int index)
    {
        var row = _rows[index];
        var display = _display.Read(row.DisplayIndex);
        _values.Position = row.Offset;
        var values = new object?[display.Count];
        for (int i = 0; i < values.Length; i++)
            values[i] = ReadValue();
        return new EditRowSnapshot(display, values, row.Unreadable);
    }

    private Row Write(EditRowSnapshot row)
    {
        long offset = _values.Seek(0, SeekOrigin.End);
        foreach (var value in row.OriginalValues)
            WriteValue(value);
        _writer.Flush();
        int displayIndex = _display.Count;
        _display.Append(row.DisplayValues);
        return new Row(displayIndex, offset, row.UnreadableColumns);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _reader.Dispose();
        _values.Dispose();
    }

    private enum ValueKind : byte
    {
        Null, Text, Bytes, Boolean, Byte, Int16, Int32, Int64, Single, Double,
        Decimal, WideDecimal, Guid, DateTime, DateTimeOffset, TimeSpan, Variant
    }

    private void WriteValue(object? value)
    {
        var kind = value switch
        {
            null => ValueKind.Null,
            string => ValueKind.Text,
            byte[] => ValueKind.Bytes,
            bool => ValueKind.Boolean,
            byte => ValueKind.Byte,
            short => ValueKind.Int16,
            int => ValueKind.Int32,
            long => ValueKind.Int64,
            float => ValueKind.Single,
            double => ValueKind.Double,
            decimal => ValueKind.Decimal,
            EditRowsDecimalValue => ValueKind.WideDecimal,
            Guid => ValueKind.Guid,
            DateTime => ValueKind.DateTime,
            DateTimeOffset => ValueKind.DateTimeOffset,
            TimeSpan => ValueKind.TimeSpan,
            EditRowsVariantValue => ValueKind.Variant,
            _ => throw new InvalidDataException($"Unsupported Edit Rows snapshot value type {value.GetType()}.")
        };
        _writer.Write((byte)kind);
        switch (value)
        {
            case string text: _writer.Write(text); break;
            case byte[] bytes: WriteBytes(bytes); break;
            case bool boolean: _writer.Write(boolean); break;
            case byte number: _writer.Write(number); break;
            case short number: _writer.Write(number); break;
            case int number: _writer.Write(number); break;
            case long number: _writer.Write(number); break;
            case float number: _writer.Write(number); break;
            case double number: _writer.Write(number); break;
            case decimal number: _writer.Write(number); break;
            case EditRowsDecimalValue number:
                _writer.Write(number.Precision);
                _writer.Write(number.Scale);
                _writer.Write(number.IsPositive);
                _writer.Write(number.Word0);
                _writer.Write(number.Word1);
                _writer.Write(number.Word2);
                _writer.Write(number.Word3);
                break;
            case Guid guid: _writer.Write(guid.ToByteArray()); break;
            case DateTime date: _writer.Write(date.ToBinary()); break;
            case DateTimeOffset date:
                _writer.Write(date.Ticks);
                _writer.Write(date.Offset.Ticks);
                break;
            case TimeSpan time: _writer.Write(time.Ticks); break;
            case EditRowsVariantValue variant:
                _writer.Write(variant.Properties);
                WriteBytes(variant.Bytes);
                break;
        }
    }

    private object? ReadValue() => (ValueKind)_reader.ReadByte() switch
    {
        ValueKind.Null => null,
        ValueKind.Text => _reader.ReadString(),
        ValueKind.Bytes => _reader.ReadBytes(_reader.ReadInt32()),
        ValueKind.Boolean => _reader.ReadBoolean(),
        ValueKind.Byte => _reader.ReadByte(),
        ValueKind.Int16 => _reader.ReadInt16(),
        ValueKind.Int32 => _reader.ReadInt32(),
        ValueKind.Int64 => _reader.ReadInt64(),
        ValueKind.Single => _reader.ReadSingle(),
        ValueKind.Double => _reader.ReadDouble(),
        ValueKind.Decimal => _reader.ReadDecimal(),
        ValueKind.WideDecimal => new EditRowsDecimalValue(_reader.ReadByte(), _reader.ReadByte(), _reader.ReadBoolean(),
            _reader.ReadInt32(), _reader.ReadInt32(), _reader.ReadInt32(), _reader.ReadInt32()),
        ValueKind.Guid => new Guid(_reader.ReadBytes(16)),
        ValueKind.DateTime => DateTime.FromBinary(_reader.ReadInt64()),
        ValueKind.DateTimeOffset => new DateTimeOffset(_reader.ReadInt64(), TimeSpan.FromTicks(_reader.ReadInt64())),
        ValueKind.TimeSpan => TimeSpan.FromTicks(_reader.ReadInt64()),
        ValueKind.Variant => new EditRowsVariantValue(_reader.ReadString(), _reader.ReadBytes(_reader.ReadInt32())),
        _ => throw new InvalidDataException("Unknown Edit Rows snapshot value type.")
    };

    private void WriteBytes(byte[] bytes)
    {
        _writer.Write(bytes.Length);
        _writer.Write(bytes);
    }
}
