using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class EditingReferenceTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter error = new();
    private string Reference => Path.Combine(folder.FullName, "Library.dll");
    private string Source => Path.Combine(folder.FullName, "Item.cs");
    private List<string> Preview => ["edit", "--check", Source, "--replace", "1", "typeof(EditBear.Editing.EditingFactory).GetHashCode()", "--preview"];

    [TearDown]
    public void TearDown()
    {
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void ReusedCommandReadsTheCurrentAssemblyAtTheSamePath()
    {
        // Arrange
        var sut = PreviewWithOriginalLibrary();
        File.Copy(typeof(TestAttribute).Assembly.Location, Reference, overwrite: true);

        // Act
        var exit = sut.Run(Preview);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0246").And.Contain("EditBear").And.Contain("No files written."));
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int Value = 1; }"));
    }

    [Test]
    public void NewPlanStartsFromTheTextWrittenAfterAnEarlierPreview()
    {
        // Arrange
        var sut = PreviewWithOriginalLibrary();
        File.WriteAllText(Source, "class Item { int Value = 2; }");

        // Act
        var exit = sut.Run(["edit", Source, "--replace", "2", "3", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int Value = 3; }"));
    }

    private EditingCommand PreviewWithOriginalLibrary()
    {
        File.WriteAllText(Source, "class Item { int Value = 1; }");
        File.Copy(typeof(EditingFactory).Assembly.Location, Reference);
        var factory = new EditingFactory();
        var command = factory.Create(TextWriter.Null, error, [Reference], false);
        var exit = command.Run(Preview);
        Assert.That(exit, Is.Zero, error.ToString());

        return command;
    }
}
