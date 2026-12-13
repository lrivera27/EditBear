using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupFile
{
    public string Path { get; set; } = string.Empty;
    public byte[] Updated { get; set; } = [];

    public string Write()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        FileWriter.Write(Path, Updated);
        return FileContent.Matches(Path, Updated) ? string.Empty : $"Verification failed for '{Path}'.";
    }
}
