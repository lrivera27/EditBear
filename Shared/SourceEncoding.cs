using System.Text;

namespace EditBear;

internal static class SourceEncoding
{
    public static string Decode(string path, byte[] bytes)
    {
        var encoding = Detect(bytes);
        var content = bytes.AsSpan(encoding.Preamble.Length);

        try
        {
            return encoding.GetString(content);
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"Unsupported encoding in '{path}'.", error);
        }
    }

    public static Encoding Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

        // UTF-32 little endian starts with the same bytes as UTF-16 little endian
        if (bytes.StartsWith<byte>([0xFF, 0xFE, 0x00, 0x00]))
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true);

        if (bytes.StartsWith<byte>([0x00, 0x00, 0xFE, 0xFF]))
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true);

        if (bytes.StartsWith<byte>([0xFF, 0xFE]))
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);

        if (bytes.StartsWith<byte>([0xFE, 0xFF]))
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    }
}
