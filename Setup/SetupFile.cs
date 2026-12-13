using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupFile
{
    public string Path { get; set; } = string.Empty;
    public byte[]? Original { get; set; }
    public byte[] Updated { get; set; } = [];

    public string Write()
    {
        if (Original == null)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            FileWriter.Write(Path, Updated);
        }
        else if (!FileWriter.TryReplace(Path, Original, Updated))
        {
            return $"'{Path}' changed during setup.";
        }

        return FileContent.Matches(Path, Updated) ? string.Empty : $"Verification failed for '{Path}'.";
    }
}
