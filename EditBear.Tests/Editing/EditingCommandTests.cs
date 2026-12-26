using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class EditingCommandTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [TestCase("Item.cs", "class Item { int Read() => 5; }")]
    [TestCase("Item.vb", "Class Item\n Function Read() As Integer\n Return 5\n End Function\nEnd Class")]
    public void ScopedPreviewLeavesTheSourceUntouched(string name, string source)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, name);
        File.WriteAllText(path, source);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Read", "--replace", "5", "7", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Would change").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("int First = Missing; int Second = 5;")]
    [TestCase("int First = Missing, Second = 5;")]
    public void CompilerCheckRejectsMovingAnExistingErrorToAnotherField(string members)
    {
        // Arrange
        var source = $"class Item {{ {members} }}";
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, source);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", "--check", path,
            "--replace", "Missing", "4", "--replace", "5", "Missing", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0103").And.Contain("Missing"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public void SummaryReportsOneVerifiedCount()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "class A { int Get() => 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Get", "--replace", "1", "2", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString().Split("Verified"), Has.Length.EqualTo(2));
        Assert.That(output.ToString(), Does.Contain("Verified 1 file in"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A { int Get() => 2; }"));
    }

    [Test]
    public void MissingFileReturnsAPlanningFailure()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Missing.cs");
        var request = new EditingRequest { Groups = [new EditingGroup { Paths = [path] }] };
        var sut = new PlanEditingUseCase(new EditBear.Writing.SourceWriter());

        // Act
        var result = sut.Execute(request, []);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<EditBear.Writing.SourceChange>>.Failure>());
        Assert.That(File.Exists(path), Is.False);
    }
}
