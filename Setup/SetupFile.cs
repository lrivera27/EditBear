using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupFile
{
    public string Path { get; set; } = string.Empty;
    public byte[] Updated { get; set; } = [];

    public string Write()
    {
        var directory = System.IO.Path.GetDirectoryName(Path);
        if (directory == null)
        {
            return $"Choose a directory for '{Path}'.";
        }

        Directory.CreateDirectory(directory);
        FileWriter.Write(Path, Updated);
        return FileContent.Matches(Path, Updated) ? string.Empty : $"Verification failed for '{Path}'.";
    }
}
