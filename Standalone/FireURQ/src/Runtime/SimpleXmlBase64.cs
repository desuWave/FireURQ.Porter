using System.Text;

namespace FireURQ.Runtime;

internal static class SimpleXmlBase64
{
    internal static unsafe string Encode(object buffer, int size, int lineLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        if (size == 0) return "";
        string encoded = buffer switch
        {
            byte[] bytes => Convert.ToBase64String(bytes, 0, size),
            AnsiString bytes => Convert.ToBase64String(bytes.ToBytes(), 0, size),
            string text => Convert.ToBase64String(BinaryBytes(text, size)),
            IntPtr pointer when pointer != IntPtr.Zero =>
                Convert.ToBase64String(new ReadOnlySpan<byte>((void*)pointer, size)),
            _ => throw new ArgumentException("Expected a byte buffer for SimpleXML binary data.", nameof(buffer))
        };
        if (lineLength <= 0 || encoded.Length < lineLength) return encoded;

        // The original Insert uses one-based indexes: the first line is one character shorter.
        var result = new StringBuilder();
        result.Append(encoded, 0, lineLength - 1);
        for (int offset = lineLength - 1; offset < encoded.Length;)
        {
            int count = Math.Min(lineLength, encoded.Length - offset);
            result.Append("\r\n").Append(encoded, offset, count);
            offset += count;
        }
        return result.ToString();
    }

    private static byte[] BinaryBytes(string text, int size)
    {
        var bytes = new byte[size];
        ReadOnlySpan<char> characters = text.AsSpan(0, size);
        for (int i = 0; i < size; i++) bytes[i] = checked((byte)characters[i]);
        return bytes;
    }

    internal static string Decode(string text)
    {
        string compact = string.Concat(text.Where(c => c > ' '));
        if (compact.Length < 4) return "";
        if (compact.Length % 4 != 0) throw new FormatException("Incomplete SimpleXML Base64 quartet.");
        int padding = compact.EndsWith("==", StringComparison.Ordinal) ? 2 : compact[^1] == '=' ? 1 : 0;
        if (compact.AsSpan(0, compact.Length - padding).Contains('='))
            throw new FormatException("Unexpected SimpleXML Base64 padding.");
        byte[] result = new byte[compact.Length / 4 * 3 - padding];
        for (int i = 0, offset = 0; i < compact.Length; i += 4)
            offset += DecodeBlock(compact.AsSpan(i, 4), result.AsSpan(offset));
        return Encoding.Latin1.GetString(result);
    }

    // SimpleXML maps unknown alphabet characters to zero.
    private static int Digit(char c) => c switch
    {
        >= 'A' and <= 'Z' => c - 'A',
        >= 'a' and <= 'z' => c - 'a' + 26,
        >= '0' and <= '9' => c - '0' + 52,
        '+' => 62, '/' => 63, _ => 0
    };

    private static int DecodeBlock(ReadOnlySpan<char> quartet, Span<byte> output)
    {
        int bits = (Digit(quartet[0]) << 18) | (Digit(quartet[1]) << 12) |
                   (Digit(quartet[2]) << 6) | Digit(quartet[3]);
        output[0] = (byte)(bits >> 16);
        if (quartet[2] == '=') return 1;
        output[1] = (byte)(bits >> 8);
        if (quartet[3] == '=') return 2;
        output[2] = (byte)bits;
        return 3;
    }

    internal static unsafe void EncodeBlock(IntPtr source, int count, IntPtr target)
    {
        if (count <= 0) return;
        string chars = Convert.ToBase64String(new ReadOnlySpan<byte>((void*)source, Math.Min(3, count)));
        Encoding.ASCII.GetBytes(chars.AsSpan(), new Span<byte>((void*)target, 4));
    }

    internal static unsafe void DecodeBlock(IntPtr source, IntPtr target)
    {
        var bytes = new ReadOnlySpan<byte>((void*)source, 4);
        Span<char> chars = stackalloc char[4];
        Encoding.Latin1.GetChars(bytes, chars);
        int count = chars[2] == '=' ? 1 : chars[3] == '=' ? 2 : 3;
        DecodeBlock(chars, new Span<byte>((void*)target, count));
    }

    internal static unsafe T WithBinaryBytes<T>(string text, Func<IntPtr, uint, T> consume)
    {
        byte[] bytes = BinaryBytes(text, text.Length);
        fixed (byte* start = bytes)
            return consume((IntPtr)start, (uint)bytes.Length);
    }
}
