using System.Text;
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
            var encoding = GetSourceEncoding(sourceBytes);
            var source = encoding.GetString(sourceBytes.AsSpan(encoding.Preamble.Length));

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

        return string.Empty;
    }

    private static Encoding GetSourceEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
        }

        // UTF-32 little endian starts with the same bytes as UTF-16 little endian
        if (bytes.StartsWith<byte>([0xFF, 0xFE, 0x00, 0x00]))
        {
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0x00, 0x00, 0xFE, 0xFF]))
        {
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0xFF, 0xFE]))
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        if (bytes.StartsWith<byte>([0xFE, 0xFF]))
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    }
}
