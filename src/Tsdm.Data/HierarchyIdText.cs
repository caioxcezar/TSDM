using System.Globalization;
using System.Text;

namespace Tsdm.Data;

/// <summary>
/// Decodes the serialized <c>hierarchyid</c> format into its canonical text, such as <c>/1/-2.18/</c>,
/// as described in the open specification [MS-SSCLRT] §3.2 (HIERARCHYID Structure).
/// </summary>
/// <remarks>
/// The value is a bit string, most significant bit first. Each label is an L prefix that selects a
/// range, an O field with the label's offset in that range (some fixed anti-ambiguity bits are
/// interleaved), and an F bit. F = 1 ends a level (<c>/</c>). F = 0 marks a "fake" level, which
/// continues the label with <c>.</c>; its integer is one less than the encoded value. Zero bits pad
/// the string to a whole byte, and the root (<c>/</c>) is the empty value.
/// </remarks>
internal static class HierarchyIdText
{
    /// <summary>One label range: the L prefix, the inclusive value range, and the O field pattern,
    /// where <c>x</c> is a value bit and <c>0</c> or <c>1</c> is a fixed bit.</summary>
    internal sealed record LabelRange(string Prefix, long Minimum, long Maximum, string Pattern)
    {
        public int ValueBits => Pattern.Count(bit => bit == 'x');
    }

    private const string Tail13 = "0xxxxxx0xxx0x1xxx";
    private static readonly string Wide32 = new string('x', 19) + Tail13;
    private static readonly string Wide48 = new string('x', 14) + "0" + new string('x', 21) + Tail13;

    internal static readonly IReadOnlyList<LabelRange> Ranges =
    [
        new("000100", -281_479_271_682_120, -4_294_971_465, Wide48),
        new("000101", -4_294_971_464, -4_169, Wide32),
        new("000110", -4_168, -73, "xxxxx0xxx0x1xxx"),
        new("0010", -72, -9, "xx0x1xxx"),
        new("00111", -8, -1, "xxx"),
        new("01", 0, 3, "xx"),
        new("100", 4, 7, "xx"),
        new("101", 8, 15, "xxx"),
        new("110", 16, 79, "xx0x1xxx"),
        new("1110", 80, 1_103, "xxx0xxx0x1xxx"),
        new("11110", 1_104, 5_199, "xxxxx0xxx0x1xxx"),
        new("111110", 5_200, 4_294_972_495, Wide32),
        new("111111", 4_294_972_496, 281_479_271_683_151, Wide48),
    ];

    /// <summary>Returns the canonical text of a serialized <c>hierarchyid</c>.</summary>
    /// <exception cref="FormatException">The bytes are not a valid <c>hierarchyid</c>.</exception>
    public static string Decode(ReadOnlySpan<byte> value)
    {
        var text = new StringBuilder("/");
        var reader = new BitReader(value);
        while (reader.AnyOnesLeft())
        {
            var range = ReadPrefix(ref reader);
            long offset = 0;
            foreach (var expected in range.Pattern)
            {
                var bit = reader.Read();
                if (expected == 'x')
                    offset = (offset << 1) | (uint)bit;
                else if (bit != expected - '0')
                    throw Malformed();
            }

            var label = range.Minimum + offset;
            var realLevel = reader.Read() == 1;
            if (!realLevel)
                label--;
            text.Append(label.ToString(CultureInfo.InvariantCulture)).Append(realLevel ? '/' : '.');
        }

        if (text[^1] == '.')
            throw Malformed();
        return text.ToString();
    }

    private static LabelRange ReadPrefix(ref BitReader reader)
    {
        // The prefixes form a prefix-free code of at most six bits.
        var prefix = new StringBuilder(6);
        while (prefix.Length < 6)
        {
            prefix.Append(reader.Read() == 1 ? '1' : '0');
            foreach (var range in Ranges)
            {
                if (range.Prefix.Length == prefix.Length && range.Prefix == prefix.ToString())
                    return range;
            }
        }

        throw Malformed();
    }

    private static FormatException Malformed() => new("The value is not a valid hierarchyid.");

    private ref struct BitReader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _position;

        public int Read()
        {
            if (_position >= _bytes.Length * 8)
                throw Malformed();
            var bit = (_bytes[_position >> 3] >> (7 - (_position & 7))) & 1;
            _position++;
            return bit;
        }

        /// <summary>Whether a set bit remains; only zero padding follows the last label.</summary>
        public readonly bool AnyOnesLeft()
        {
            for (var position = _position; position < _bytes.Length * 8; position++)
            {
                if (((_bytes[position >> 3] >> (7 - (position & 7))) & 1) == 1)
                    return true;
            }

            return false;
        }
    }
}
