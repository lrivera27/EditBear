using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RefactoringCommandTests
{
    private const string Original = "class Item { int Read() => 5; }";
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Path.Combine(folder.FullName, "Item.cs"), Original);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [TestCase("--replace-total")]
    [TestCase("--replace-total=2")]
    public void FailedSecondStepLeavesTheFirstStepUnwritten(string operation)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "Item?.cs", operation, "5", "8", "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("No files written"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Item.cs")), Is.EqualTo(Original));
        Assert.That(output.ToString(), Does.Not.Contain("Verified"));
    }

    [Test]
    public void PreviewResolvesRenamedMethodInTheNextStep()
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "Item?.cs", "--in", "Load", "--replace", "5", "8",
            "--root", folder.FullName, "--preview"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Would change Item.cs"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Item.cs")), Is.EqualTo(Original));
    }

    [Test]
    public void PreviewConfirmsCountsForTheRenamedMethods()
    {
        // Arrange
        var sut = CreateCommand(summary: true);
        List<string> arguments = ["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "Item.cs", "--in", "Load*", "--replace-total", "5", "8",
            "--root", folder.FullName, "--preview"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("--in=1 'Load*' --replace-total=1"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Item.cs")), Is.EqualTo(Original));
    }

    [Test]
    public void ScopedTotalUsesTheRenamedMethodInTheCurrentPlan()
    {
        // Arrange
        var sut = CreateCommand(summary: true);
        List<string> arguments = ["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "Item.cs", "--in=1", "Load*", "--replace-total=1", "5", "8",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("made 1 replacement. Verified 1 file in"));
        Assert.That(output.ToString(), Does.Not.Contain("--replace-total"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Item.cs")), Is.EqualTo("class Item { int Load() => 8; }"));
    }

    [Test]
    public void InvalidSourceIsAReadFailureBeforePlanning()
    {
        // Arrange
        File.WriteAllText(Path.Combine(folder.FullName, "Broken.cs"), "class Missing {");
        var sut = new LoadRefactoringUseCase(new SourceWriter(), []);

        // Act
        var result = sut.Execute(folder.FullName);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .StartWith("Fix the C# syntax error first."));
    }

    [Test]
    public void MissingReferenceIsAReadFailureBeforePlanning()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Missing.dll");
        var sut = new LoadRefactoringUseCase(new SourceWriter(), [path]);

        // Act
        var result = sut.Execute(folder.FullName);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contain("Missing.dll"));
    }

    [Test]
    public void SuccessfulChainReportsVerifiedStepsOnceInOrder()
    {
        // Arrange
        var sut = CreateCommand(summary: true);
        List<string> arguments = ["refactor", "rename", "Item.Read", "Load",
            "--then", "edit", "Item.cs", "--in", "Load", "--replace", "5", "8",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain(", then made 1 replacement in Load. Verified 1 file in"));
        Assert.That(File.ReadAllText(Path.Combine(folder.FullName, "Item.cs")), Is.EqualTo("class Item { int Load() => 8; }"));
    }

    private RefactoringCommand CreateCommand(bool summary = false)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], summary, writer);
    }
}
