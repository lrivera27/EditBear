using System.Text;

namespace EditBear.ExtractEnums;

public class ExtractionFileWriter
{
    public static string SourceBackupPath(string sourcePath)
    {
        return sourcePath + ".editbear-backup";
    }

    public SourceReplacementResult ReplaceSource(string stagedSource, string sourcePath, byte[] originalBytes)
    {
        var backupPath = SourceBackupPath(sourcePath);
        File.Move(sourcePath, backupPath);

        try
        {
            var displacedBytes = File.ReadAllBytes(backupPath);
            if (!displacedBytes.AsSpan().SequenceEqual(originalBytes))
            {
                return RestoreSource(sourcePath, backupPath, $"'{sourcePath}' changed during extraction.");
            }

            // A save at the original path must win while the captured version is in the backup
            File.Copy(stagedSource, sourcePath, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return RestoreSource(sourcePath, backupPath, $"Could not replace '{sourcePath}'. {exception.Message}");
        }

        var error = string.Empty;
        try
        {
            var displacedBytes = File.ReadAllBytes(backupPath);
            if (displacedBytes.AsSpan().SequenceEqual(originalBytes))
            {
                File.Delete(backupPath);
            }
            else
            {
                error = $"'{sourcePath}' was replaced. A concurrent edit is preserved at '{backupPath}'.";
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"'{sourcePath}' was replaced. Check the recovery copy at '{backupPath}'. {exception.Message}";
        }

        return new SourceReplacementResult
        {
            Applied = true,
            Error = error,
        };
    }

    public string RollBackOutput(string path, string originalText, Encoding encoding)
    {
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        var recoveryPath = path + ".editbear-" + Guid.NewGuid().ToString("N") + ".backup";
        try
        {
            File.Move(path, recoveryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Could not move '{path}' during rollback. {exception.Message}";
        }

        try
        {
            if (File.GetAttributes(recoveryPath).HasFlag(FileAttributes.ReparsePoint))
            {
                return $"A replacement link for '{path}' is preserved at '{recoveryPath}'.";
            }

            var bytes = File.ReadAllBytes(recoveryPath);
            var preamble = encoding.Preamble;
            var originalBytes = encoding.GetBytes(originalText);
            if (bytes.AsSpan().StartsWith(preamble) && bytes.AsSpan(preamble.Length).SequenceEqual(originalBytes))
            {
                File.Delete(recoveryPath);
                return string.Empty;
            }

            File.Copy(recoveryPath, path, overwrite: false);
            File.Delete(recoveryPath);
            return $"Changes to '{path}' were preserved.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Could not finish rolling back '{path}'. The displaced file is at '{recoveryPath}'. {exception.Message}";
        }
    }

    private static SourceReplacementResult RestoreSource(string sourcePath, string backupPath, string error)
    {
        try
        {
            File.Copy(backupPath, sourcePath, overwrite: false);
            File.Delete(backupPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error += $" The displaced source is preserved at '{backupPath}'. {exception.Message}";
        }

        return new SourceReplacementResult
        {
            Error = error,
        };
    }
}
