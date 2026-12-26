using System.Runtime.Versioning;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

[Platform("Linux")]
[SupportedOSPlatform("linux")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LinuxReplacementTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [TestCase(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [TestCase(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.UserExecute)]
    public void PreservesModeOnReplacement(UnixFileMode mode)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "before");
        File.SetUnixFileMode(path, mode);
        var sut = new SourceWriter();
        var change = new SourceChange { Path = path, Original = sut.Read(path), Text = "after" };

        // Act
        var result = sut.Apply([change]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<WriteOutcome>>.Success>());
        Assert.That(File.GetUnixFileMode(path), Is.EqualTo(mode));
        Assert.That(File.ReadAllText(path), Is.EqualTo("after"));
    }

    [Test]
    public void RejectsSpecialPermissionsBeforeWriting()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "before");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.SetUser);
        var sut = new SourceWriter();
        var change = new SourceChange { Path = path, Original = sut.Read(path), Text = "after" };

        // Act
        var result = sut.Apply([change]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contains("permissions"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("before"));
        Assert.That(folder.GetFiles(), Has.Length.EqualTo(1));
    }
}
