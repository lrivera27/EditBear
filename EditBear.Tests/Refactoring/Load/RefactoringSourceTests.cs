using System.Text;
using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Load;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RefactoringSourceTests
{
    private const int CallerCount = 96;
    private const string Declaration = "public enum Finish { Satin }";
    private const string Usage = "class Poster { public Finish Paper => Finish.Satin; }";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string First => Path.Combine(root.FullName, "A.cs");
    private string Last => Path.Combine(root.FullName, "Z.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(First, Declaration);
        File.WriteAllText(Last, Usage, Encoding.Unicode);

        for (var index = 1; index <= CallerCount; index++)
        {
            var path = Path.Combine(root.FullName, $"Item{index:D2}.cs");
            File.WriteAllText(path, $"class Item{index} {{ Finish Kind => Finish.Satin; }}");
        }
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public async Task ManyCallersRetainSourceOrderAndEncoding()
    {
        // Arrange
        var arguments = new List<string> { "rename", "Finish.Satin", "Gloss", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        var lines = output.ReplaceLineEndings("\n");
        Assert.That(lines, Does.Contain("Changed A.cs\nChanged Item01.cs").And.Contain("Changed Item96.cs\nChanged Z.cs"));
        Assert.That(lines, Does.Contain("Verified 98 written files"));
        Assert.That(File.ReadAllText(Last), Is.EqualTo("class Poster { public Finish Paper => Finish.Gloss; }"));
        var bytes = File.ReadAllBytes(Last);
        Assert.That(bytes[..2], Is.EqualTo(new byte[] { 0xFF, 0xFE }));
    }

    [Test]
    public async Task EarlierSyntaxErrorWinsOverLaterReadFailure()
    {
        // Arrange
        File.WriteAllText(First, "class Broken {");
        File.WriteAllBytes(Last, [0xFF]);
        var arguments = new List<string> { "rename", "Finish.Satin", "Gloss", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Fix the C# syntax error first.").And.Contain("A.cs").And.Not.Contain("encoding"));
        Assert.That(File.ReadAllText(First), Is.EqualTo("class Broken {"));
        Assert.That(File.ReadAllBytes(Last), Is.EqualTo(new byte[] { 0xFF }));
    }

    [Test]
    public async Task EarlierReadFailureWinsOverLaterSyntaxError()
    {
        // Arrange
        File.WriteAllBytes(First, [0xFF]);
        File.WriteAllText(Last, "class Broken {");
        var arguments = new List<string> { "rename", "Finish.Satin", "Gloss", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Unsupported encoding").And.Contain("A.cs").And.Not.Contain("syntax error"));
        Assert.That(File.ReadAllBytes(First), Is.EqualTo(new byte[] { 0xFF }));
        Assert.That(File.ReadAllText(Last), Is.EqualTo("class Broken {"));
    }

    [Test]
    public void AChangedEncodingAfterLoadingBlocksTheBatch()
    {
        // Arrange
        var sut = new SourceWriter();
        var load = new LoadRefactoringUseCase(sut, []);
        var loaded = load.Execute(root.FullName);
        Assert.That(loaded, Is.TypeOf<Result<LoadRefactoringResult>.Success>());
        File.WriteAllText(Last, Usage);
        var first = new SourceChange { Path = First, Original = Declaration, Text = "public enum Finish { Gloss }" };
        var last = new SourceChange { Path = Last, Original = Usage, Text = "class Poster { }" };

        // Act
        var result = sut.Apply([first, last]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contains("Source changed since planning"));
        Assert.That(File.ReadAllText(First), Is.EqualTo(Declaration));
        Assert.That(File.ReadAllText(Last), Is.EqualTo(Usage));
    }
}
