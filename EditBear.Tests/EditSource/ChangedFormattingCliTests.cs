using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class ChangedFormattingCliTests
{
    private const string Source = "class Sample\r\n{\r\n\t/// <summary>\r\n\t/// Counts\r\n\t/// </summary>\r\n"
        + "\tpublic int Count()\r\n\t{\r\n\t\tvar value = 1;\r\n\t\tvalue++;\r\n\t\treturn value;\r\n\t}\r\n}\r\n";
    private string _root = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-format-").FullName;
        _path = Path.Combine(_root, "Sample.cs");
        File.WriteAllText(_path, Source, Encoding.UTF8);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task CleanPreviewAndApply_KeepTabsBomDocMarkersAndStatementGroups()
    {
        var args = new List<string>
        {
            "edit", "--check", "--check-format", "Sample.cs",
            "--replace", "/// Counts", "/// Counts\n\t///\n\t/// items",
            "--in", "Count", "--replace", "value++;", "value++;\n\nvalue += 2;",
        };
        var original = File.ReadAllBytes(_path);
        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview, Does.Contain("Checked changed XML").And.Contain("Would change Sample.cs").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));

        var apply = await TestCli.Run(_root, [.. args, "--apply"], 0);
        var expected = Source.Replace("/// Counts", "/// Counts\r\n\t///\r\n\t/// items")
            .Replace("value++;", "value++;\r\n\r\n\t\tvalue += 2;");
        Assert.That(apply, Does.Contain("Checked changed XML").And.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllBytes(_path), Is.EqualTo(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(expected))));
    }

    [TestCase("value++;", "value++;\n\t\t\tvalue++;", "indented beyond")]
    [TestCase("return value;", "return value;\n", "block boundary")]
    [TestCase("var value = 1;", "\nvar value = 1;", "block boundary")]
    public async Task ScopedFormattingFailure_StopsAllWrites(string before, string after, string reason)
    {
        var other = Path.Combine(_root, "Other.cs");
        File.WriteAllText(other, "class Other { int Value => 5; }");
        var original = File.ReadAllBytes(_path);
        var output = await TestCli.Run(_root, ["--summary", "edit", "--check-format", "Other.cs", "--replace", "5", "6",
            "--next", "Sample.cs", "--in", "Count", "--replace", before, after, "--apply"], 1);

        Assert.That(output, Does.Contain("Sample.cs(").And.Contain(reason).And.Contain("No files written").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
        Assert.That(File.ReadAllText(other), Is.EqualTo("class Other { int Value => 5; }"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task BareDocLine_RequiresMarkerOnlyWhenRequested(string mode)
    {
        var change = new List<string> { "Sample.cs", "--replace", "/// Counts", "/// Counts\n \t\n\t/// items" };
        var original = File.ReadAllBytes(_path);
        var output = await TestCli.Run(_root, ["edit", "--check-format", .. change, mode], 1);
        Assert.That(output, Does.Contain("Sample.cs(5)").And.Contain("Keep the /// marker").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));

        var normal = await TestCli.Run(_root, ["edit", .. change, "--apply"], 0);
        Assert.That(normal, Does.Contain("Verified").And.Not.Contain("Checked changed XML"));
        Assert.That(File.ReadAllText(_path), Does.Contain("Counts\r\n \t\r\n\t/// items"));
    }

    [Test]
    public async Task ExistingGapsAndIndentation_DoNotBlockTokenChanges()
    {
        var source = Source.Replace("Counts", "Counts\r\n\r\n\t/// items").Replace("value++;", "\tvalue++;");
        File.WriteAllText(_path, source);
        await TestCli.Run(_root, ["edit", "--check-format", "Sample.cs", "--replace", "Counts", "Totals",
            "--replace", "items", "units", "--in", "Count", "--replace", "value++;", "Count();", "--apply"], 0);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Counts", "Totals").Replace("items", "units").Replace("value++;", "Count();")));
    }

    [TestCase("Raw.cs", "class C { void M() { var text = \"\"\"\n/// A\n/// B\n\"\"\";\n} }", "/// A")]
    [TestCase("Xml.vb", "Class C\nSub M()\nDim x = <doc>\n''' A\n''' B\n</doc>\nEnd Sub\nEnd Class", "''' A")]
    public async Task LiteralContent_IsNotCodeOrDocumentation(string name, string source, string token)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, source);
        await TestCli.Run(_root, ["edit", "--check-format", name, "--replace", token, "\n" + token + "\n", "--apply"], 0);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source.Replace(token, "\n" + token + "\n")));
    }

    [Test]
    public async Task VisualBasicDocs_RequireTheVisualBasicMarker()
    {
        var path = Path.Combine(_root, "Item.vb");
        const string source = "''' <summary>\n''' A\n''' </summary>\nClass Item\nEnd Class";
        File.WriteAllText(path, source);
        var args = new List<string> { "edit", "--check-format", "Item.vb", "--replace", "''' A" };
        var output = await TestCli.Run(_root, [.. args, "''' A\n\n''' B", "--apply"], 1);
        Assert.That(output, Does.Contain("Keep the ''' marker"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        await TestCli.Run(_root, [.. args, "''' A\n'''\n''' B", "--apply"], 0);
    }
}
