using EditBear.ExtractEnums;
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
            NewFileWriter.Write(Path, Updated);
            return FileContent.Matches(Path, Updated) ? string.Empty : $"Verification failed for '{Path}'.";
        }

        var staged = NewFileWriter.TemporaryPath(Path);
        try
        {
            File.WriteAllBytes(staged, Updated);
            return new ExtractionFileWriter().ReplaceSource(staged, Path, Original, Updated).Error;
        }
        finally
        {
            File.Delete(staged);
        }
    }
}
