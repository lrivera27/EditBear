using System.Text;

namespace EditBear.FileEdits;

internal static class FileContent
{
    internal const string LineBreakCharacters = "\r\n\u0085\u2028\u2029";

    internal static string GetLineBreak(string source)
    {
        var firstBreak = source.AsSpan().IndexOfAny(LineBreakCharacters);
        if (firstBreak < 0 || source[firstBreak] == '\n')
        {
            return "\n";
        }

        return source.AsSpan(firstBreak).StartsWith("\r\n") ? "\r\n" : source[firstBreak].ToString();
    }

    public static string Decode(ReadOnlySpan<byte> bytes, Encoding? encoding = null)
    {
        encoding ??= GetSourceEncoding(bytes);
        return encoding.GetString(bytes[encoding.Preamble.Length..]);
    }

    internal static Encoding GetSourceEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
        }

        // UTF-32 little endian starts with the same bytes as UTF-16 little endian
        if (bytes.StartsWith<byte>([0xFF, 0xFE, 0x00, 0x00]))
        {
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0x00, 0x00, 0xFE, 0xFF]))
        {
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0xFF, 0xFE]))
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        if (bytes.StartsWith<byte>([0xFE, 0xFF]))
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    }

    public static byte[] Encode(string text, Encoding encoding)
    {
        var preamble = encoding.Preamble;
        if (preamble.IsEmpty)
        {
            return encoding.GetBytes(text);
        }

        var bytes = new byte[preamble.Length + encoding.GetByteCount(text)];
        preamble.CopyTo(bytes);
        var payload = bytes.AsSpan(preamble.Length);
        encoding.GetBytes(text, payload);
        return bytes;
    }

    public static bool Matches(string path, byte[] expected)
    {
        return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            && File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
    }
}
