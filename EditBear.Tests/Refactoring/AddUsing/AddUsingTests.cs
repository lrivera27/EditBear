using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.AddUsing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class AddUsingTests
{
    private const string Original = "class Page { Widget Value; }\n";
    private const string Diagnostic = "Page.cs(1,14): error CS0246: The type or namespace name 'Widget' could not be found (are you missing a using directive or an assembly reference?)";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string Page => Path.Combine(root.FullName, "Page.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Page, Original);
        File.WriteAllText(Path.Combine(root.FullName, "Widget.cs"), "namespace Lib; public class Widget { }\n");
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [Test]
    public void InsertsTheImportAfterTheHeaderAndBeforeDocumentation()
    {
        // Arrange
        File.WriteAllText(Page, "// header\r\n/// <summary>Page</summary>\r\nclass Page { Widget Value; }\r\n");
        var sut = CreateCommand(TextReader.Null);

        // Act
        var exit = sut.Run(["add-using", "Page.cs", "Widget", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Page), Is.EqualTo("// header\r\nusing Lib;\r\n/// <summary>Page</summary>\r\nclass Page { Widget Value; }\r\n"));
        Assert.That(output.ToString(), Does.Contain("Verified 1 file"));
    }

    [Test]
    public void RepeatedBuildErrorsIdentifyOneCurrentDiagnostic()
    {
        // Arrange
        using var input = new StringReader(Diagnostic + " [App.csproj]\n" + Diagnostic);
        var sut = CreateCommand(input);

        // Act
        var exit = sut.Run(["add-using", "--from-build", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Page), Is.EqualTo("using Lib;\nclass Page { Widget Value; }\n"));
    }

    [TestCase("")]
    [TestCase("Page.cs(2,14): error CS0246: Previous diagnostic")]
    [TestCase(Diagnostic + "\nOther.cs(1,1): error CS0246: Another error")]
    public void RejectsAnUnmatchedBuildLogWithoutChangingTheSource(string build)
    {
        // Arrange
        using var input = new StringReader(build);
        var sut = CreateCommand(input);

        // Act
        var exit = sut.Run(["add-using", "--from-build", "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Expected a current missing type diagnostic."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Page), Is.EqualTo(Original));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public void ListsBothNamespacesWhenTwoTypesMatch(string mode)
    {
        // Arrange
        File.WriteAllText(Path.Combine(root.FullName, "Other.cs"), "namespace Other; public class Widget { }");
        var sut = CreateCommand(TextReader.Null);

        // Act
        var exit = sut.Run(["add-using", "Page.cs", "Widget", "--root", root.FullName, mode]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Lib.Widget").And.Contain("Other.Widget"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Page), Is.EqualTo(Original));
    }

    private RefactoringCommand CreateCommand(TextReader input)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(input, output, error, [], true, writer);
    }
}
