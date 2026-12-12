using System.Security.Cryptography;
using System.Text;
using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class ExtractionFileWriter
{
    private const int MaximumFileNameLength = 255;
    private const string SourceBackupSuffix = ".editbear-backup";

    public static string SourceBackupPath(string sourcePath)
    {
        var fileName = Path.GetFileName(sourcePath);
        var backupName = fileName + SourceBackupSuffix;
        var backupNameLength = OperatingSystem.IsWindows() ? backupName.Length : Encoding.UTF8.GetByteCount(backupName);
        if (backupNameLength <= MaximumFileNameLength)
        {
            return sourcePath + SourceBackupSuffix;
        }

        // A stable sibling name still lets the next run find a backup after interruption
        var identity = OperatingSystem.IsWindows() ? fileName.ToUpperInvariant() : fileName;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        var directory = Path.GetDirectoryName(sourcePath) ?? string.Empty;
        return Path.Combine(directory, ".editbear-source-" + Convert.ToHexString(hash) + ".backup");
    }

    public SourceReplacementResult ReplaceSource(string stagedSource, string sourcePath, byte[] originalBytes)
    {
        return ReplaceSource(stagedSource, sourcePath, originalBytes, File.ReadAllBytes(stagedSource));
    }

    public SourceReplacementResult ReplaceSource(
        string stagedSource,
        string sourcePath,
        byte[] originalBytes,
        byte[] expectedSource)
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
            File.Move(stagedSource, sourcePath, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return RestoreSource(sourcePath, backupPath, $"Could not replace '{sourcePath}'. {exception.Message}");
        }

        var error = string.Empty;
        try
        {
            // Keep the original recoverable until the final path matches the planned bytes
            if (!FileContent.Matches(sourcePath, expectedSource))
            {
                error = $"Verification failed for '{sourcePath}'. The original is at '{backupPath}'.";
            }
            else if (FileContent.Matches(backupPath, originalBytes))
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

        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var recoveryPath = Path.Combine(directory, ".editbear-" + Guid.NewGuid().ToString("N") + ".backup");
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

            if (FileContent.Matches(recoveryPath, FileContent.Encode(originalText, encoding)))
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
