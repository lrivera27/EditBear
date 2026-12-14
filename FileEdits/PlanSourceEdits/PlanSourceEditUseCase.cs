namespace EditBear.FileEdits;

internal class PlanSourceEditUseCase
{
    public PlannedSourceEdit Execute(string path, Func<string, SourceEditContent> planContent)
    {
        var planned = new PlannedSourceEdit();
        try
        {
            var sourcePath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(sourcePath);
            if (directory == null || !SourceFiles.IsSource(sourcePath))
            {
                planned.Error = "Choose a .cs or .vb source file.";
                return planned;
            }

            var sourceError = ValidateSource(sourcePath);
            if (sourceError.Length > 0)
            {
                planned.Error = sourceError;
                return planned;
            }

            var sourceBytes = File.ReadAllBytes(sourcePath);
            var encoding = FileContent.GetSourceEncoding(sourceBytes);
            var source = FileContent.Decode(sourceBytes, encoding);

            var content = planContent(source);
            if (content.Error.Length > 0)
            {
                planned.Error = $"'{sourcePath}': {content.Error}";
                return planned;
            }

            planned.SourcePath = sourcePath;
            planned.DestinationDirectory = directory;
            planned.OriginalBytes = sourceBytes;
            planned.Encoding = encoding;
            planned.Content = content;
            planned.PreviewPaths = [sourcePath];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            planned.Error = $"Could not plan edit for '{path}'. {exception.Message}";
        }

        return planned;
    }

    internal static string ValidateSource(string sourcePath)
    {
        var file = new FileInfo(sourcePath);
        if (!file.Exists)
        {
            return $"Choose an existing source file. Could not find '{sourcePath}'.";
        }

        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return $"Choose a regular source file. Received '{sourcePath}'.";
        }

        if (file.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            return $"Choose a writable source file. Received '{sourcePath}'.";
        }

        return FileWriter.ValidateReplacement(file);
    }
}
