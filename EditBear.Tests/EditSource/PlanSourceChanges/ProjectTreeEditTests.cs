using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class ProjectTreeEditTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-project-trees-").FullName;
        File.WriteAllText(Path.Combine(_root, "Shop.csproj"),
            "<Project><PropertyGroup><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("\n", false)]
    [TestCase("\r\n", true)]
    public async Task ScopedEdits_SeeTheLatestNamesAfterFileAndMethodChanges(string newline, bool unicode)
    {
        var file = Path.Combine(_root, "Store.cs");
        var encoding = unicode ? Encoding.Unicode : new UTF8Encoding(false);
        var source = Store("CopyB", "25", "size", "25").ReplaceLineEndings(newline);
        var expected = Store("ReadB", "30", "limit", "36").ReplaceLineEndings(newline);
        File.WriteAllText(file, source, encoding);
        var args = new List<string>
        {
            "--summary", "edit", "Store.cs", "--replace", "CopyB", "ReadB",
            "--in=2", "Read*", "--replace", "25", "30",
            "--in", "ReadB", "--replace", "30", "35", "--rename", "size", "limit",
            "--replace", "limit = 35", "limit = 36",
        };

        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview, Does.Contain("matched 2 methods").And.Contain("Would change Store.cs"));
        Assert.That(File.ReadAllBytes(file), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(source))));

        var result = await TestCli.Run(_root, [.. args, "--apply"], 0);

        Assert.That(result, Does.Contain("Verified 1 file"));
        Assert.That(File.ReadAllBytes(file), Is.EqualTo(encoding.GetPreamble().Concat(encoding.GetBytes(expected))));
    }

    [Test]
    public async Task ScopedEdit_RejectsDirectivesIntroducedByAnEarlierReplacement()
    {
        var file = Path.Combine(_root, "Store.cs");
        var source = Store("CopyB", "25", "size", "25");
        File.WriteAllText(file, source);

        var error = await TestCli.Run(_root, ["--summary", "edit", "Store.cs",
            "--replace", "// café", "#if DEBUG\n// café\n#endif",
            "--in", "ReadA", "--replace", "25", "30", "--apply"], 1);

        Assert.That(error, Does.Contain("preprocessor directives").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [TestCase("long", true)]
    [TestCase("int", false)]
    public async Task ManyFiles_KeepImplicitUsingsAndCheckTheUntouchedCaller(string returnType, bool valid)
    {
        const int count = 160;
        var files = Enumerable.Range(0, count).Select(index => $"Policy{index}.cs").ToList();
        foreach (var name in files)
        {
            File.WriteAllText(Path.Combine(_root, name), Policy(name, "int", 25));
        }

        var caller = $"class Shop {{ public {returnType} Max() => Policy{count - 1}.Page(50); }}";
        var path = Path.Combine(_root, "Shop.cs");
        File.WriteAllText(path, caller);
        var args = new List<string>
        {
            "--summary", "edit", "Policy*.cs", "--replace", "int Page", "long Page",
            "--in", "Page", "--replace", "25", "30",
        };

        if (valid)
        {
            var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
            var lines = preview.ReplaceLineEndings("\n").TrimEnd().Split('\n').ToList();
            var paths = files.Order(StringComparer.Ordinal).Select(name => $"Would change {name}");
            Assert.That(lines, Is.EqualTo(paths));
        }

        var result = await TestCli.Run(_root, [.. args, "--apply"], valid ? 0 : 1);

        if (valid)
        {
            Assert.That(result, Does.Contain($"Verified {count} files"));
        }
        else
        {
            Assert.That(result, Does.Contain("Shop.cs").And.Contain("CS0266").And.Not.Contain("Verified"));
        }

        foreach (var name in files)
        {
            var expected = valid ? Policy(name, "long", 30) : Policy(name, "int", 25);
            Assert.That(File.ReadAllText(Path.Combine(_root, name)), Is.EqualTo(expected), name);
        }

        Assert.That(File.ReadAllText(path), Is.EqualTo(caller));
    }

    [TestCase("Missing + 3", true)]
    [TestCase("Missing + Missing", false)]
    public async Task ProjectCheck_CountsRepeatedDiagnosticsInEachDeclaration(string replacement, bool valid)
    {
        var file = Path.Combine(_root, "Store.cs");
        const string source = "class Store { int Get() => Missing + 2; int Get(int id) => Missing + Missing; }";
        File.WriteAllText(file, source);

        var output = await TestCli.Run(_root, ["--summary", "edit", "Store.cs", "--in", "Get()",
            "--replace", "Missing + 2", replacement, "--apply"], valid ? 0 : 1);

        var expected = valid ? source.Replace("Missing + 2", replacement) : source;
        Assert.That(File.ReadAllText(file), Is.EqualTo(expected));
        Assert.That(output, Does.Contain(valid ? "Verified 1 file" : "CS0103"));
    }

    private static string Store(string method, string first, string local, string second)
    {
        return $$"""
            #nullable enable
            // café
            class Store
            {
                int ReadA() => {{first}};
                int {{method}}() { var {{local}} = {{second}}; return {{local}}; }
                int History() => 25;
            }
            """;
    }

    private static string Policy(string file, string returnType, int limit)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return $$"""
            class {{name}}
            {
                public static {{returnType}} Page(int requested) => Math.Min(requested, {{limit}});
                public static int History(int requested) => Math.Min(requested, 25);
            }
            """;
    }
}
