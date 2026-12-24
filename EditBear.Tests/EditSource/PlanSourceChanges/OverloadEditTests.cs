using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class OverloadEditTests
{
    private const string Original = """
        using System;
        class Reader
        {
            public int Read() => 25;
            public int Read(int x) { var size = x + 25; Func<int> used = () => size; return used(); }
            public int Read(int x, string key) { var size = key.Length + 25; return size; }
            public int Read(ref int x) { var size = x + 25; return size; }
        }
        class Archive
        {
            public int Read(int x) { var size = x + 25; return size * 10; }
        }
        """;

    private string _root = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-overloads-").FullName;
        _path = Path.Combine(_root, "Reader.cs");
        File.WriteAllText(Path.Combine(_root, "Example.csproj"), "<Project />");
        File.WriteAllText(_path, Original);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public async Task Overloads_KeepDistinctBodiesAndOwners(string mode)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "Reader.cs",
            "--body", "Archive.Read(int)", "return x * 8;",
            "--body", "Reader.Read(ref int)", "return x * 5;",
            "--body", "Reader.Read()", "40",
            "--body", "Reader.Read(int,string)", "return x + key.Length;", mode], 0);

        var expected = Original.Replace("var size = x + 25; return size * 10;", "return x * 8;")
            .Replace("var size = x + 25; return size;", "return x * 5;")
            .Replace("=> 25;", "=> 40;")
            .Replace("var size = key.Length + 25; return size;", "return x + key.Length;");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(mode == "--preview" ? Original : expected));
        Assert.That(output, Does.Contain(mode == "--preview" ? "Would change Reader.cs" : "4 method bodies. Verified 1 file"));
    }

    [Test]
    public async Task Overloads_RenameDifferentVariablesAndCapturesInTheSameCommand()
    {
        var result = await TestCli.Run(_root, ["--summary", "edit", "Reader.cs",
            "--in", "Archive.Read(int)", "--rename", "size", "old",
            "--in", "Reader.Read(int, string)", "--rename", "size", "length",
            "--in", "Reader.Read(int)", "--rename", "size", "count", "--apply"], 0);

        var expected = Original.Replace("var size = x + 25; return size * 10;", "var old = x + 25; return old * 10;")
            .Replace("var size = key.Length + 25; return size;", "var length = key.Length + 25; return length;")
            .Replace("var size = x + 25; Func<int> used = () => size;", "var count = x + 25; Func<int> used = () => count;");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
        Assert.That(result, Does.Contain("renamed 3 locals. Verified 1 file"));
    }

    [TestCase("Reader.Read(int, string)", "Reader.Read(int,string)")]
    [TestCase("Read(int, string)", "Reader.Read(int,string)")]
    [TestCase("Reader.Read(int, string)", "Read(int,string)")]
    [TestCase("Reader.Read(int,string)", "Reader.Read (int,string)")]
    public async Task RepeatedOrOverlappingSelections_SeeEarlierChanges(string first, string second)
    {
        var report = await TestCli.Run(_root, ["--summary", "edit", "Reader.cs",
            "--in", "Reader.Read()", "--replace", "25", "50",
            "--in", first, "--replace", "25", "40", "--in", second, "--replace", "40", "60", "--apply"], 0);

        var expected = Original.Replace("=> 25;", "=> 50;").Replace("key.Length + 25", "key.Length + 60");
        Assert.That(report, Does.Contain("3 replacements. Verified 1 file"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [TestCase("Read(int)", "ambiguous")]
    [TestCase("Read(long)", "Could not find")]
    public async Task RefusedOverload_ReportsTheFirstProblemInRequestOrder(string bad, string why)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "Reader.cs",
            "--in", "Read(ref int)", "--rename", "size", "limit",
            "--in", bad, "--rename", "size", "total", "--in", "Read(short)", "--rename", "size", "other", "--apply"], 1);

        Assert.That(output, Does.Contain("Change 2 ").And.Contain(why).And.Not.Contain("Read(short)").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Original));
    }

    [Test]
    public async Task DifferentOwners_KeepTheDocumentationWithTheRequestedMethod()
    {
        var source = """
            class Old
            {
                /// <summary>read</summary>
                int Get() => 1;
            }
            class Current
            {
                /// <summary>read</summary>
                int Get() => 2;
            }
            """.ReplaceLineEndings();
        File.WriteAllText(_path, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Reader.cs",
            "--in", "Current.Get", "--replace-comment", "read", "new",
            "--in", "Old.Get", "--replace-comment", "read", "old", "--apply"], 0);

        var expected = source.Replace("read</summary>" + Environment.NewLine + "    int Get() => 1;",
            "old</summary>" + Environment.NewLine + "    int Get() => 1;").Replace(">read<", ">new<");
        Assert.That(output, Does.Contain("Verified 1 file"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [Test]
    public async Task SameNameInVisualBasic_UsesCaseInsensitiveTypesAndOwners()
    {
        var source = """
            Class First
                Function Read(x As Integer) As Integer
                    Return x + 25
                End Function
                Function Read(x As String) As Integer
                    Return x.Length + 25
                End Function
            End Class
            Class Other
                Function Read(x As Integer) As Integer
                    Return x * 25
                End Function
            End Class
            """;
        var path = Path.Combine(_root, "Readers.vb");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Readers.vb",
            "--in", "other.read(integer)", "--replace", "25", "4",
            "--in", "FIRST.Read(string)", "--replace", "25", "8",
            "--in", "first.READ(STRING)", "--replace", "8", "9", "--apply"], 0);

        Assert.That(output, Does.Contain("3 replacements. Verified 1 file"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace("x * 25", "x * 4").Replace("x.Length + 25", "x.Length + 9")));
    }
}
