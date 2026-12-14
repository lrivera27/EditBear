using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.AddUsing;

[TestFixture]
public class AddUsingCliTests
{
    private const string Model = "namespace Models; public class Widget {}";
    private const string Page = "class Page { Widget Create() => new Widget(); Models.Widget Other() => new(); }";
    private string _root = string.Empty;
    private string _page = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-using-").FullName;
        _page = Path.Combine(_root, "Page.cs");
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        File.WriteAllText(Path.Combine(_root, "Widget.cs"), Model);
        File.WriteAllText(_page, Page);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task UniqueType_AddsOneImportForAllMissingUsesOnly(string mode)
    {
        var output = await TestCli.Run(_root, ["--summary", "add-using", "Page.cs", "Widget", mode], 0);

        var apply = mode == "--apply";
        Assert.That(output, Does.Contain("using Models").And.Contain("Page.cs").And.Not.Contain("Create()"));
        Assert.That(output.Contains("Verified 1 file"), Is.EqualTo(apply));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(apply ? "using Models;\n" + Page : Page));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Widget.cs")), Is.EqualTo(Model));
    }

    [TestCase("\r\n", "utf-16")]
    [TestCase("\n", "utf-8")]
    public async Task Apply_PreservesHeaderDocsBomAndLineBreaks(string newline, string encodingName)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        var header = $"// résumé{newline}#nullable enable{newline}";
        var body = $"/// <summary>Widget</summary>{newline}class Page {{ void Run() {{ var x = new Widget(); }} }}";
        File.WriteAllText(_page, header + body, encoding);

        await TestCli.Run(_root, ["add-using", "Page.cs", "Widget", "--apply"], 0);

        var expected = header + "using Models;" + newline + body;
        Assert.That(File.ReadAllBytes(_page), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(expected))));
    }

    [Test]
    public async Task GenericFrameworkType_UsesArityAndKeepsGlobalUsingsFirst()
    {
        const string header = "global using System; // retained\n";
        const string body = "class Page { List<int> Items = new(); }";
        File.WriteAllText(_page, header + body);

        await TestCli.Run(_root, ["add-using", "Page.cs", "List", "--apply"], 0);

        Assert.That(File.ReadAllText(_page), Is.EqualTo(header + "using System.Collections.Generic;\n" + body));
    }

    [Test]
    public async Task DuplicateTypes_ListBothWithoutWriting()
    {
        File.WriteAllText(Path.Combine(_root, "Other.cs"), "namespace Archive; public class Widget {}");

        var error = await TestCli.Run(_root, ["add-using", "Page.cs", "Widget", "--apply"], 1);

        Assert.That(error, Does.Contain("Archive.Widget").And.Contain("Models.Widget"));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page));
    }

    [TestCase("using Models; class Page { Widget Value; }", "Widget")]
    [TestCase("class Page { Models.Widget Value; }", "Widget")]
    [TestCase("class Page { Other.Widget Value; }", "Widget")]
    [TestCase("class Page { Widget Value; Widget<int> Other; }", "Widget")]
    [TestCase("class Page { Unknown Value; }", "Unknown")]
    [TestCase("// CodeAnalysis\nclass Page { SyntaxTree Value; }", "SyntaxTree")]
    [TestCase("class Page { FileEditResult Value; }", "FileEditResult")]
    [TestCase("class Page { Widget Value; Missing Other; }", "Widget")]
    [TestCase("class Page { }", "Widget")]
    [TestCase("using W = Widget; class Page {}", "Widget")]
    [TestCase("#if DEBUG\n#endif\nclass Page { Widget Value; }", "Widget")]
    public async Task UnsupportedOrResolvedTarget_RefusesWithoutWriting(string source, string name)
    {
        File.WriteAllText(_page, source);

        var error = await TestCli.Run(_root, ["add-using", "Page.cs", name, "--apply"], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("Verified").And.Not.Contain("Unhandled exception"));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(source));
    }

    [TestCase("class Page { Widget Value; Detail Other; }", "CS0104")]
    [TestCase("class Page { Widget Value; int Run() => 1.CountItems(); }", "binding")]
    public async Task Conflict_RejectsNewErrorsAndSilentExtensionRebinding(string body, string expected)
    {
        const string definitions = """
            namespace Previous
            {
                public class Detail {}
                public static class Old { public static int CountItems(this object obj) => 1; }
            }
            namespace Models
            {
                public class Detail {}
                public static class New { public static int CountItems(this int obj) => 2; }
            }
            """;
        File.WriteAllText(Path.Combine(_root, "Other.cs"), definitions);
        var source = "using Previous;\n" + body;
        File.WriteAllText(_page, source);

        var error = await TestCli.Run(_root, ["add-using", "Page.cs", "Widget", "--apply"], 1);

        Assert.That(error, Does.Contain(expected));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(source));
    }

    [TestCase("ProjectReference")]
    [TestCase("Compile")]
    public async Task CustomProjectInputs_RefuseBeforeWriting(string item)
    {
        var project = $"<Project><ItemGroup><{item} Include=\"Other\" /></ItemGroup></Project>";
        File.WriteAllText(Path.Combine(_root, "App.csproj"), project);

        var error = await TestCli.Run(_root, ["add-using", "Page.cs", "Widget", "--apply"], 1);

        Assert.That(error, Does.Contain(item));
        Assert.That(File.ReadAllText(_page), Is.EqualTo(Page));
    }
}
