using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class BodyBatchTests
{
    private string _root = string.Empty;
    private string _source = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-bodies-").FullName;
        _source = Path.Combine(_root, "Policy.cs");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", "\r\n", true)]
    [TestCase("--apply", "\r\n", true)]
    [TestCase("--apply", "\n", false)]
    public async Task Bodies_KeepSignaturesUnselectedOverloadsAndFileBytes(string mode, string newline, bool unicode)
    {
        var encoding = unicode ? Encoding.Unicode : Encoding.UTF8;
        var original = """
            class Policy
            {
                int Read(int rows)
                {
                    return rows;
                }

                int Read() => 4;

                // Keep the trailing comment too
                int Upper(int rows) => rows; // upper
            }

            class Archive
            {
                int Read(int rows) => rows;
                int Count() { return 3; }
            }
            """.ReplaceLineEndings(newline);
        File.WriteAllText(_source, original, encoding);
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");

        var report = await TestCli.Run(_root,
            ["--summary", "edit", "Policy.cs", "--body", "Archive.Count", "return 40;",
                "--body", "Policy.Read(int)", "rows += 2;\nreturn rows;",
                "--body", "Upper", "rows + 1", mode], 0);

        var expected = original.Replace("return rows;", "rows += 2;" + newline + "        return rows;")
            .Replace("=> rows; // upper", "=> rows + 1; // upper").Replace("return 3;", "return 40;");
        var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(mode == "--preview" ? original : expected));
        Assert.That(File.ReadAllBytes(_source), Is.EqualTo(bytes));
        Assert.That(report, Does.Contain(mode == "--preview" ? "Would change Policy.cs" : "updated 3 method bodies. Verified 1 file"));
    }

    [Test]
    public async Task Bodies_ResolveRepeatedTargetsAndFollowUpEditsInOrder()
    {
        const string original = "class Policy { int Left() => 1; int Right() => 2; }";
        File.WriteAllText(_source, original);
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");

        var report = await TestCli.Run(_root,
            ["--summary", "edit", "Policy.cs", "--body", "Left", "100", "--body", "Right", "20",
                "--next", "Policy.cs", "--body", "Left", "300", "--in", "Left", "--replace", "300", "30", "--apply"], 0);

        Assert.That(report, Does.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo("class Policy { int Left() => 30; int Right() => 20; }"));
    }

    [TestCase("Read", "20", "ambiguous")]
    [TestCase("Read(int)", " ", "nonblank")]
    [TestCase("Read(int)", "20; int Added() => 7", "expression")]
    [TestCase("Block", "{ return 30; }", "statements")]
    [TestCase("Block", "return 30; } int Added() { return 7;", "statements")]
    [TestCase("R*", "30", "Could not find")]
    [TestCase("Region", "return 30;", "directives")]
    public async Task Bodies_ReportTheFirstBadRequestWithoutWriting(string method, string body, string expected)
    {
        const string original = """
            class Policy
            {
                int Read(int rows) => rows;
                int Read() => 4;
                int Block() { return 5; }
                int Region()
                {
            #region Amount
                    return 6;
            #endregion
                }
                int End() => 7;
            }
            """;
        File.WriteAllText(_source, original);

        var error = await TestCli.Run(_root,
            ["--summary", "edit", "Policy.cs", "--body", "End", "8", "--body", method, body,
                "--body", "Absent", "9", "--apply"], 1);

        Assert.That(error, Does.Contain("Change 2 ").And.Contain(expected).And.Not.Contain("Absent").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(original));
    }

    [Test]
    public async Task Bodies_CheckTheCombinedProjectBeforeWritingEitherFile()
    {
        const string original = "class Policy { int Left() => 1; int Right() => 2; }";
        const string other = "class Other { int Read() => 5; }";
        File.WriteAllText(_source, original);
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");
        var path = Path.Combine(_root, "Other.cs");
        File.WriteAllText(path, other);

        var error = await TestCli.Run(_root,
            ["--summary", "edit", "Other.cs", "--body", "Read", "10", "--next", "Policy.cs",
                "--body", "Left", "20", "--body", "Right", "Missing()", "--apply"], 1);

        Assert.That(error, Does.Contain("CS0103").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(other));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(original));
    }
}
