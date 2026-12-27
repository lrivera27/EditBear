using EditBear.Movement;
using NUnit.Framework;

namespace EditBear.Tests.Movement;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class MovementCommandTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("editbear-move-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [Test]
    public void ExistingDestinationPreservesSource()
    {
        // Arrange
        var source = Path.Combine(folder.FullName, "A.cs");
        var target = Path.Combine(folder.FullName, "B.cs");
        File.WriteAllText(source, "class A {}");
        File.WriteAllText(target, "class B {}");
        using var error = new StringWriter();
        var factory = new MovementFactory();
        var sut = factory.Create(false, [], TextWriter.Null, error);

        // Act
        var status = sut.Run(["move-file", source, target, "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("already exists"));
        Assert.That(File.ReadAllText(source), Is.EqualTo("class A {}"));
        Assert.That(File.ReadAllText(target), Is.EqualTo("class B {}"));
    }

    [TestCase("A.cs", "B.cs")]
    [TestCase("A.vb", "B.vb")]
    public void MovePreservesBytes(string from, string to)
    {
        // Arrange
        var source = Path.Combine(folder.FullName, from);
        var target = Path.Combine(folder.FullName, to);
        byte[] original = [0xEF, 0xBB, 0xBF, 13, 10];
        File.WriteAllBytes(source, original);
        using var error = new StringWriter();
        var factory = new MovementFactory();
        var sut = factory.Create(false, [], TextWriter.Null, error);

        // Act
        var status = sut.Run(["move-file", source, target, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.ReadAllBytes(target), Is.EqualTo(original));
        Assert.That(File.Exists(source), Is.False);
    }
}
