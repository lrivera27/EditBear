using EditBear.EditSource;
using EditBear.FileEdits;

namespace EditBear.InspectSource;

internal class InspectSourceUseCase
{
    public SourceEditContent Execute(string path, string? name = null)
    {
        return Execute(path, [name]);
    }

    public SourceEditContent Execute(string path, List<string?> selectors)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".cs" or ".vb"))
        {
            return new SourceEditContent { Error = "Choose a .cs or .vb source file." };
        }

        try
        {
            var source = FileContent.Decode(File.ReadAllBytes(path), out _);
            var sections = new List<string>();
            foreach (var name in selectors.DefaultIfEmpty())
            {
                var result = extension == ".cs"
                    ? CSharpOutline.Inspect(source, name)
                    : VisualBasicSource.Inspect(source, name, out _);
                if (result.Error.Length > 0)
                {
                    result.RemainingSource = string.Join(Environment.NewLine, sections);
                    return result;
                }

                sections.Add(result.RemainingSource);
            }

            return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, sections) };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new SourceEditContent { Error = $"Could not inspect '{path}'. {exception.Message}" };
        }
    }
}
