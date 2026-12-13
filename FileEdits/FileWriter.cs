using System.Security.AccessControl;
using System.Security.Principal;

namespace EditBear.FileEdits;

internal static class FileWriter
{
    // A staged sibling inherits the directory's permissions, even when the original does not
    public static string ValidateReplacement(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        var file = new FileInfo(path);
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
        var staged = TemporaryPath(destination);
        try
        {
            File.WriteAllBytes(staged, contents);
            File.Move(staged, destination);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    public static bool TryReplace(string path, byte[] original, byte[] updated)
    {
        var staged = TemporaryPath(path);
        try
        {
            File.WriteAllBytes(staged, updated);
            if (!FileContent.Matches(path, original))
            {
                return false;
            }

            File.Move(staged, path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(staged);
        }
    }

    public static string TemporaryPath(string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        var temporaryName = ".editbear-" + Guid.NewGuid().ToString("N") + ".tmp";
        return Path.Combine(directory, temporaryName);
    }
}
