namespace EditBear.FileEdits;

internal static class NewFileWriter
{
    public static void Write(string destination, byte[] contents)
    {
        var staged = TemporaryPath(destination);
        try
        {
            File.WriteAllBytes(staged, contents);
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
