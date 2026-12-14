using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.MoveMethod;

[TestFixture]
public class StaticMoveCliTests
{
    private const string Method = "    // Keep with Render\n    public static string Render(int n = 0) => new StringBuilder().Append(n).ToString();\n";
    private const string Source = "using System.Text;\nusing System.Collections.Generic;\nnamespace Books;\npublic static class Old\n{\n"
        + Method + "    public static string Render(string s) => s;\n    public static string Self() => Render(3);\n"
        + "    public static List<StringBuilder> Builders() => new();\n}\n";
    private const string Destination = "namespace Books;\r\npublic static class New\r\n{\r\n}\r\n";
    private const string Caller = """
        using Books;
        class Call
        {
            // Old.Render(0)
            string Run() => Old.Render() + Old.Render("Old.Render(2)") + Other.Render(2);
        }
        class Other { public static string Render(int n) => ""; }
        """;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-static-move-").FullName;
        Write("Books.csproj", "<Project />");
        Write("Old.cs", Source);
        Write("New.cs", Destination, Encoding.Unicode);
        Write("Call.cs", Caller, Encoding.UTF8);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Move_ImportsOnlyRequiredNamespaceAndUpdatesExactCalls(string mode)
    {
        var output = await Move(mode, 0);

        var apply = mode == "--apply";
        var origin = Source.Replace(Method, "").Replace("=> Render(3)", "=> New.Render(3)");
        var target = "using System.Text;\r\n" + Destination.Replace("}", Method.ReplaceLineEndings("\r\n") + "}");
        var caller = Caller.Replace("Old.Render()", "New.Render()");
        AssertBytes("Old.cs", apply ? origin : Source, new UTF8Encoding(false));
        AssertBytes("New.cs", apply ? target : Destination, Encoding.Unicode);
        AssertBytes("Call.cs", apply ? caller : Caller, Encoding.UTF8);
        Assert.That(output, Does.Not.Contain("StringBuilder"));
        Assert.That(output.Contains("Verified 3 files"), Is.EqualTo(apply));
    }

    [Test]
    public async Task Move_QualifiesAnotherNamespaceWithoutDuplicatingAnImport()
    {
        var target = "using System.Text;\nnamespace Tools;\npublic static class New {}";
        Write("New.cs", target);

        await Move("--apply", 0);

        Assert.That(Read("New.cs").Split("using System.Text;"), Has.Length.EqualTo(2));
        Assert.That(Read("Call.cs"), Is.EqualTo(Caller.Replace("Old.Render()", "global::Tools.New.Render()")));
    }

    [TestCase("private static string Secret() => \"x\";", "Secret()", "private dependency")]
    [TestCase("private string Secret() => \"x\";", "Secret()", "CS0120")]
    [TestCase("private string Secret() => \"x\";", "new Old().Secret()", "private dependency")]
    [TestCase("public string Secret() => \"x\";", "new Old().Secret()", "instance dependency")]
    public async Task Move_RejectsDependenciesBeforeAnyWrites(string dependency, string expression, string reason)
    {
        Write("Old.cs", Source.Replace("static class Old", "class Old")
            .Replace(Method, dependency + "\n" + Method.Replace("new StringBuilder().Append(n).ToString()", expression)));

        await Reject(reason);
    }

    [TestCase("System.Func<int, string> Read = Old.Render;", "direct")]
    [TestCase("string Run(dynamic n) => Old.Render(n);", "dynamic")]
    [TestCase("string Run() => nameof(Old.Render);", "ambiguous")]
    [TestCase("int Run() => Unknown;", "CS0103")]
    public async Task Move_RejectsUnsupportedUsesAndIncompleteProjects(string code, string reason)
    {
        Write("Call.cs", $"using Books; class Call {{ {code} }}");

        await Reject(reason);
    }

    [TestCase("New.cs")]
    [TestCase("Call.cs")]
    public async Task Move_ReadOnlyTargetStopsEveryWrite(string file)
    {
        var path = Path.Combine(_root, file);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            await Reject("writable");
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Test]
    public async Task Move_RejectsACompilingButDifferentBinding()
    {
        Write("New.cs", "namespace Books; public static class New { public class StringBuilder { public string Append(int n) => \"\"; } }");

        await Reject("different dependencies");
    }

    [Test]
    public async Task Move_RejectsAmbiguousNewNamespace()
    {
        Write("Other.cs", "namespace Tools; public class StringBuilder {}");
        Write("New.cs", "using Tools;\n" + Destination);

        await Reject("CS0104");
    }

    [Test]
    public async Task Move_RejectsInstanceMethod()
    {
        Write("Old.cs", "public class Old { public string Render(int n) => n.ToString(); }");
        Write("Call.cs", "class Call { string Run() => new Old().Render(3); }");

        await Reject("static method");
    }

    [Test]
    public async Task Move_LeavesFullyQualifiedUsesAloneWithoutImportingInferredTypes()
    {
        var body = "{ var text = new System.Text.StringBuilder(); return text.Append(n).ToString(); }";
        Write("Old.cs", Source.Replace("=> new StringBuilder().Append(n).ToString();", body));

        await Move("--apply", 0);

        Assert.That(Read("New.cs"), Does.Contain(body).And.Not.Contain("using System.Text;"));
    }

    [Test]
    public async Task Move_RejectsNestedCallerProject()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Tests"));
        Write(Path.Combine("Tests", "Other.csproj"), "<Project />");
        Write(Path.Combine("Tests", "Tests.cs"), "class Test { string Run() => Books.Old.Render(); }");

        await Reject("nested projects");
    }

    private async Task Reject(string reason)
    {
        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
        var before = files.ToDictionary(file => file, File.ReadAllBytes);

        var output = await Move("--apply", 1);

        Assert.That(output, Does.Contain(reason).And.Not.Contain("Verified"));
        Assert.That(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), Is.EquivalentTo(files));
        foreach (var file in files)
        {
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(before[file]));
        }
    }

    private Task<string> Move(string mode, int exit)
    {
        return TestCli.Run(_root, ["--summary", "move-method", "Old.cs", "Old.Render(int)", "New.cs", "--update-callers", mode], exit);
    }

    private void Write(string file, string text, Encoding? encoding = null)
    {
        File.WriteAllText(Path.Combine(_root, file), text, encoding ?? new UTF8Encoding(false));
    }

    private string Read(string file)
    {
        return File.ReadAllText(Path.Combine(_root, file));
    }

    private void AssertBytes(string file, string expected, Encoding encoding)
    {
        var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(expected));
        Assert.That(File.ReadAllBytes(Path.Combine(_root, file)), Is.EqualTo(bytes));
    }
}
