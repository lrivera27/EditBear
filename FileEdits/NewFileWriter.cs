using System.Text;

namespace EditBear.FileEdits;

internal static class NewFileWriter
{
    public static void Write(string destination, string contents, Encoding encoding)
    {
        var staged = TemporaryPath(destination);
        try
        {
            File.WriteAllText(staged, contents, encoding);
            File.Move(staged, destination);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    public static string TemporaryPath(string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        return Path.Combine(directory, ".editbear-" + Guid.NewGuid().ToString("N") + ".tmp");
    }
}
