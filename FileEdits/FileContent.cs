using System.Text;

namespace EditBear.FileEdits;

internal static class FileContent
{
    public static byte[] Encode(string text, Encoding encoding)
    {
        var preamble = encoding.Preamble;
        if (preamble.IsEmpty)
        {
            return encoding.GetBytes(text);
        }

        var bytes = new byte[preamble.Length + encoding.GetByteCount(text)];
        preamble.CopyTo(bytes);
        encoding.GetBytes(text, bytes.AsSpan(preamble.Length));
        return bytes;
    }

    public static bool Matches(string path, byte[] expected)
    {
        return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            && File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
    }
}
