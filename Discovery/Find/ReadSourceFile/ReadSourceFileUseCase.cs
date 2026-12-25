namespace EditBear.Discovery;

public class ReadSourceFileUseCase
{
    private const string SourceExtension = ".cs";

    public ReadSourceFileResult Execute(string path)
    {
        var extension = Path.GetExtension(path);
        if (!SourceExtension.Equals(extension, StringComparison.OrdinalIgnoreCase))
        {
            return new ReadSourceFileResult { Error = "Expected a C# source file (.cs)." };
        }

        try
        {
            var text = File.ReadAllText(path);
            return new ReadSourceFileResult { Text = text };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new ReadSourceFileResult { Error = exception.Message };
        }
    }
}
