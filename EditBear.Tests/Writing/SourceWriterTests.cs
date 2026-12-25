using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SourceWriterTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [TestCase("Item.cs")]
    [TestCase("Item.vb")]
    public void ExistingDestinationStopsBatchBeforeFirstWrite(string name)
    {
        // Arrange
        var sut = new SourceWriter();
        var first = Path.Combine(folder.FullName, "First.cs");
        var existing = Path.Combine(folder.FullName, name);
        File.WriteAllText(existing, "existing");
        var create = new SourceChange { Path = first, Text = "first" };
        var conflict = new SourceChange { Path = existing, Text = "replacement" };

        // Act
        var error = sut.Apply([create, conflict]);

        // Assert
        Assert.That(error, Does.Contain("already exists"));
        Assert.That(File.Exists(first), Is.False);
        Assert.That(File.ReadAllText(existing), Is.EqualTo("existing"));
    }
}
