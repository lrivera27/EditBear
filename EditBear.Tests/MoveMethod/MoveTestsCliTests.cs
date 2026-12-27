using System.Text;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.MoveMethod;

[TestFixture]
public class MoveTestsCliTests
{
    private const string First = "    /// Keep this\n    [Test]\n    public void First() {} // first\n";
    private const string Second = "    [TestCase(1)]\n    [TestCase(2)]\n    public void Second(int n) {}\n";
    private const string Helper = "    [SetUp] public void Prepare() {}\n";
    private const string Original = "class A\n{\n" + Helper + First + Second + "}\n";
    private const string Target = "class B\r\n{\r\n    void Last() {}\r\n}\r\n";
    private string _directory = string.Empty;
    private string _source = string.Empty;
    private string _destination = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-tests-").FullName;
        _source = Path.Combine(_directory, "A.cs");
        _destination = Path.Combine(_directory, "B.cs");
        File.WriteAllText(_source, Original);
        File.WriteAllText(_destination, Target, Encoding.Unicode);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("A.cs", "class Saved {}", Target)]
    [TestCase("B.cs", Original, "class Saved {}")]
    public void OrderedMoveRejectsInterveningSaves(string name, string source, string destination)
    {
        // Arrange
        var sut = new SourceWriter();
        var insert = new SourceChange
        {
            Path = _destination,
            Original = sut.Read(_destination),
            Text = Target.Insert(Target.LastIndexOf('}'), First)
        };
        var remove = new SourceChange
        {
            Path = _source,
            Original = sut.Read(_source),
            Text = Original.Replace(First, "")
        };
        var changed = Path.Combine(_directory, name);
        File.WriteAllText(changed, "class Saved {}");

        // Act
        var result = sut.Apply([insert, remove]);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .Contains(changed));
        Assert.That(result, Has
            .Property("Error")
            .Contains("changed"));
        Assert.That(result is Result<List<WriteOutcome>>.Failure { HasPartialResult: false }, Is.True);
        Assert.That(File.ReadAllText(_source), Is.EqualTo(source));
        Assert.That(File.ReadAllText(_destination), Is.EqualTo(destination));
    }

    [TestCase("--preview", "--before")]
    [TestCase("--apply", "--before")]
    [TestCase("--apply", "--after")]
    public async Task MoveTests_MovesOneGroupInSourceOrderWithCommentsAndCases(string mode, string placement)
    {
        var output = await TestCli.Run(_directory, ["--summary", "move-tests", "A.cs", "A.Second(int)",
            "First", "B.cs", placement, "Last", mode], 0);

        var apply = mode == "--apply";
        var group = (First + "\n" + Second).ReplaceLineEndings("\r\n");
        var index = placement == "--before" ? Target.IndexOf("    void", StringComparison.Ordinal) : Target.LastIndexOf('}');
        var expected = apply ? Target.Insert(index, group) : Target;
        Assert.That(File.ReadAllText(_source), Is.EqualTo(apply ? "class A\n{\n" + Helper + "}\n" : Original));
        Assert.That(File.ReadAllBytes(_destination), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expected))));
        Assert.That(output, Does.Contain("A.cs").And.Contain("B.cs"));
        Assert.That(output.Contains("moved 2 test methods. Verified 2 files"), Is.EqualTo(apply));
    }

    [TestCase("TestCase<int>(42)")]
    [TestCase("Xunit.Fact")]
    [TestCase("TestMethod")]
    [TestCase("Theory")]
    public async Task MoveTests_RecognizesTestAttributesWithoutLoadingTheFramework(string attribute)
    {
        var test = $"[{attribute}] public void Check() {{}}";
        File.WriteAllText(_source, $"class A {{ {test} }}");

        await TestCli.Run(_directory, ["move-tests", "A.cs", "Check", "B.cs", "--apply"], 0);

        Assert.That(File.ReadAllText(_destination), Does.Contain(test));
        Assert.That(File.ReadAllText(_source), Does.Not.Contain(test));
    }

    [TestCase("Prepare")]
    [TestCase("Missing")]
    [TestCase("A.First()")]
    [TestCase("Second(string)")]
    public async Task MoveTests_InvalidLaterSelectionDoesNotMoveTheFirstTest(string selector)
    {
        await TestCli.Run(_directory, ["move-tests", "A.cs", "First", selector, "B.cs", "--apply"], 1);

        Assert.That(File.ReadAllText(_source), Is.EqualTo(Original));
        Assert.That(File.ReadAllText(_destination), Is.EqualTo(Target));
    }

    [Test]
    public async Task MoveTests_ConflictOnSecondTestLeavesBothFilesAlone()
    {
        const string conflict = "class B { void Second() {} }";
        File.WriteAllText(_destination, conflict);

        await TestCli.Run(_directory, ["move-tests", "A.cs", "First", "Second", "B.cs", "--apply"], 1);

        Assert.That(File.ReadAllText(_source), Is.EqualTo(Original));
        Assert.That(File.ReadAllText(_destination), Is.EqualTo(conflict));
    }

    [TestCase("\"\"\"\n            a\n            b\n            \"\"\"")]
    [TestCase("@\"a\n   b\n\nc\"")]
    [TestCase("$\"\"\"\n            value {1}\n            \"\"\"")]
    public async Task MoveTests_PreservesMultilineLiteralDataAcrossIndentAndNewlineChanges(string literal)
    {
        var test = $"  [NUnit.Framework.TestCaseSourceAttribute(nameof(Data))]\n  public void Check(int n)\n  {{\n    var s = {literal};\n  }}";
        File.WriteAllText(_source, "class A\n{\n" + test + "\n}\n");

        await TestCli.Run(_directory, ["move-tests", "A.cs", "Check", "B.cs", "--apply"], 0);

        var moved = File.ReadAllText(_destination);
        Assert.That(moved, Does.Contain("    [NUnit.Framework.TestCaseSourceAttribute(nameof(Data))]\r\n    public void Check"));
        Assert.That(moved, Does.Contain("var s = " + literal + ";\r\n"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo("class A\n{\n}\n"));
    }
}
