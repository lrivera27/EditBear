using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class InspectSourceUseCase
{
    public SourceEditContent Execute(string path, string? name = null)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".cs" or ".vb"))
        {
            return new SourceEditContent { Error = "Choose a .cs or .vb source file." };
        }

        try
        {
            var source = FileContent.Decode(File.ReadAllBytes(path), out _);
            return extension == ".cs"
                ? CSharpOutline.Inspect(source, name)
                : VisualBasicSource.Inspect(source, name, out _);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new SourceEditContent { Error = $"Could not inspect '{path}'. {exception.Message}" };
        }
    }
}
