using NUnit.Framework;

namespace EditBear.Tests.Shared.Profiling;

public class ReleaseProfilingTests
{
    private string root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        var directory = Directory.CreateTempSubdirectory("editbear-no-profile-");
        root = directory.FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(root, recursive: true);
    }

    [Test]
    public async Task ReleaseIgnoresTheProfileDirectory()
    {
        // Arrange
        var arguments = new List<string> { "--help" };

        // Act
        await TestCli.Run(root, arguments, 0, profileDirectory: root);

        // Assert
        var sut = Directory.GetFiles(root);

        Assert.That(sut, Is.Empty);
    }
}
