using System.Security.AccessControl;
using System.Security.Principal;

namespace EditBear.FileEdits;

internal static class FileWriter
{
    // A staged sibling inherits the directory's permissions, even when the original does not
    public static string ValidateReplacement(FileInfo file)
    {
        if (!OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        var path = file.FullName;
        if (file.Attributes.HasFlag(FileAttributes.Encrypted))
        {
            return $"Cannot safely replace encrypted file '{path}'.";
        }

        var access = file.GetAccessControl(AccessControlSections.Access);
        if (access.AreAccessRulesProtected || access.GetAccessRules(true, false, typeof(SecurityIdentifier)).Count > 0)
        {
            return $"Cannot safely replace '{path}' with custom file permissions.";
        }

        return string.Empty;
    }

    public static void Write(string destination, byte[] contents)
    {
        StageAndMove(destination, contents, original: null);
    }

    public static bool TryReplace(string path, byte[] original, byte[] updated)
    {
        return StageAndMove(path, updated, original);
    }

    private static bool StageAndMove(string path, byte[] contents, byte[]? original)
    {
        var staged = TemporaryPath(path);
        var moved = false;
        try
        {
            File.WriteAllBytes(staged, contents);
            if (original != null && !FileContent.Matches(path, original))
            {
                return false;
            }

            File.Move(staged, path, overwrite: original != null);
            moved = true;
            return true;
        }
        finally
        {
            if (!moved)
            {
                File.Delete(staged);
            }
        }
    }

    public static string TemporaryPath(string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        var temporaryName = ".editbear-" + Guid.NewGuid().ToString("N") + ".tmp";
        return Path.Combine(directory, temporaryName);
    }
}
