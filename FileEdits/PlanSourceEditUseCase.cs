using EditBear.ExtractEnums;

namespace EditBear.FileEdits;

internal class PlanSourceEditUseCase
{
    public PlannedSourceEdit Execute(string path, Func<string, SourceEditContent> planContent)
    {
        var planned = new PlannedSourceEdit();
        try
        {
            var sourcePath = Path.GetFullPath(path);
            var extension = Path.GetExtension(sourcePath);
            if (!extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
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
            var source = FileContent.Decode(sourceBytes, out var encoding);

            var content = planContent(source);
            if (content.Error.Length > 0)
            {
                planned.Error = $"'{sourcePath}': {content.Error}";
                return planned;
            }

            planned.SourcePath = sourcePath;
            planned.DestinationDirectory = Path.GetDirectoryName(sourcePath)!;
            planned.OriginalBytes = sourceBytes;
            planned.Encoding = encoding;
            planned.Content = content;
            planned.ReservedPaths = [ExtractionFileWriter.SourceBackupPath(sourcePath)];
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
        var backupPath = ExtractionFileWriter.SourceBackupPath(sourcePath);
        if (Path.Exists(backupPath))
        {
            return $"A previous edit left a recovery copy at '{backupPath}'. Review it before retrying.";
        }

        if (!File.Exists(sourcePath))
        {
            return $"Choose an existing source file. Could not find '{sourcePath}'.";
        }

        if (File.GetAttributes(sourcePath).HasFlag(FileAttributes.ReparsePoint))
        {
            return $"Choose a regular source file. Received '{sourcePath}'.";
        }

        return NewFileWriter.ValidateReplacement(sourcePath);
    }
}
