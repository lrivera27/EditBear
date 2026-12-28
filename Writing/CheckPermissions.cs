using System.Security.AccessControl;
using System.Security.Principal;

namespace EditBear.Writing;

internal class CheckPermissions
{
    public string? CheckParents(string path)
    {
        for (var parent = Directory.GetParent(path); parent != null; parent = parent.Parent)
        {
            // Existing directory attributes identify links without resolving their destinations
            var linked = parent.Exists
                ? parent.Attributes.HasFlag(FileAttributes.ReparsePoint)
                : parent.LinkTarget != null;

            if (linked)
                return $"Cannot write through linked directory '{parent.FullName}'.";
        }

        return null;
    }

    public string? Validate(FileInfo file)
    {
        return CheckTarget(file) ?? CheckWindowsAccess(file);
    }

    public string? CheckTarget(FileInfo file)
    {
        file.Refresh();

        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return $"Choose a regular source file. Received '{file.FullName}'.";

        if (file.IsReadOnly)
            return $"Choose a writable source file. Received '{file.FullName}'.";

        if (file.Attributes.HasFlag(FileAttributes.Encrypted))
            return $"Cannot replace encrypted file '{file.FullName}'.";

        if (OperatingSystem.IsLinux())
        {
            var access = new LinuxPermissions();

            return access.Read(file.FullName) ? null : $"Cannot verify file permissions for '{file.FullName}'.";
        }

        if (!OperatingSystem.IsWindows())
            return $"Cannot verify file permissions for '{file.FullName}'.";

        return null;
    }

    public string? CheckWindowsAccess(FileInfo file, FileStream? source = null)
    {
        // Linux checks ownership, mode and extended attributes on the path in CheckTarget
        if (!OperatingSystem.IsWindows())
            return null;

        // A replacement could inherit broader permissions from its parent
        var security = source?.GetAccessControl() ?? file.GetAccessControl(AccessControlSections.Access);
        var explicitRules = security.GetAccessRules(true, false, typeof(SecurityIdentifier));

        if (security.AreAccessRulesProtected || explicitRules.Count != 0)
            return $"Cannot replace '{file.FullName}' with custom file permissions.";

        return null;
    }

    public FileStream CreateStage(string path)
    {
        // The writer supplies every planned byte in a single write
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            BufferSize = 0
        };

        if (OperatingSystem.IsLinux())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        return new FileStream(path, options);
    }

    public void Preserve(string? original, string staged)
    {
        if (!OperatingSystem.IsLinux())
            return;

        var access = new LinuxPermissions();

        if (!access.Read(original ?? staged))
            throw new IOException($"Cannot verify file permissions for '{original ?? staged}'.");

        access.Apply(staged);
    }

    public bool Matches(string original, string staged)
    {
        if (!OperatingSystem.IsLinux())
            return true;

        var access = new LinuxPermissions();

        return access.Read(original) && access.Matches(staged);
    }
}
