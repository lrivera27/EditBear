using System.Security.AccessControl;
using System.Security.Principal;
using NUnit.Framework;

namespace EditBear.Tests;

[TestFixture]
public class ReplacementPermissionTests
{
    [TestCase("Item.cs", true)]
    [TestCase("Item.vb", false)]
    [TestCase("AGENTS.md", true)]
    public async Task CustomPermissions_StopReplacementBeforeAnyWrites(string name, bool protectInheritance)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows file permissions");
            return;
        }

        var root = Directory.CreateTempSubdirectory("editbear-permissions-");
        try
        {
            var file = new FileInfo(Path.Combine(root.FullName, name));
            var other = Path.Combine(root.FullName, "Other.cs");
            const string original = "class Original {}";
            File.WriteAllText(other, original);
            File.WriteAllText(file.FullName, original);

            var access = file.GetAccessControl();
            if (protectInheritance)
            {
                access.SetAccessRuleProtection(true, preserveInheritance: true);
            }
            else
            {
                using var user = WindowsIdentity.GetCurrent();
                access.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.Read, AccessControlType.Allow));
            }

            file.SetAccessControl(access);
            var before = file.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            var error = name == "AGENTS.md"
                ? await TestCli.Run(root.FullName, ["setup", "--apply"], 1)
                : await TestCli.Run(root.FullName, ["edit", "Other.cs", name, "--replace", "Original", "Changed", "--apply"], 1);

            Assert.That(error, Does.Contain("custom file permissions"));
            Assert.That(file.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access), Is.EqualTo(before));
            Assert.That(File.ReadAllText(file.FullName), Is.EqualTo(original));
            Assert.That(File.ReadAllText(other), Is.EqualTo(original));
            Assert.That(root.GetFileSystemInfos(), Has.Length.EqualTo(2));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
