using System.Security.AccessControl;
using System.Security.Principal;

namespace EditBear.Writing;

internal class CheckPermissions
{
    public string? CheckParents(string path)
    {
        for (var parent = Directory.GetParent(path); parent != null; parent = parent.Parent)
        {
            if (parent.LinkTarget != null || parent.Exists && parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return $"Cannot write through linked directory '{parent.FullName}'.";
            }
        }

        return null;
    }

    public string? Validate(FileInfo file)
    {
        file.Refresh();
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return $"Choose a regular source file. Received '{file.FullName}'.";
        }

        if (file.IsReadOnly)
        {
            return $"Choose a writable source file. Received '{file.FullName}'.";
        }

        if (file.Attributes.HasFlag(FileAttributes.Encrypted))
        {
            return $"Cannot replace encrypted file '{file.FullName}'.";
        }

        if (!OperatingSystem.IsWindows())
        {
            return $"Cannot verify file permissions for '{file.FullName}'.";
        }

        // A replacement could inherit broader permissions from its parent
        var security = file.GetAccessControl(AccessControlSections.Access);
        var explicitRules = security.GetAccessRules(true, false, typeof(SecurityIdentifier));
        if (security.AreAccessRulesProtected || explicitRules.Count != 0)
        {
            return $"Cannot replace '{file.FullName}' with custom file permissions.";
        }

        return null;
    }
}
