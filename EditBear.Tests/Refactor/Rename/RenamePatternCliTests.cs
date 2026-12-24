using NUnit.Framework;

namespace EditBear.Tests.Refactor.Rename;

[TestFixture]
public class RenamePatternCliTests
{
    private const string Contract = """
        namespace App;
        public interface IApi
        {
            int GetFirst(int id);
            int GetLast(int id);
        }
        """;
    private const string Implementation = """
        namespace App;
        public class Api : IApi
        {
            public virtual int GetFirst(int id) => id;
            public int GetLast(int id) => GetFirst(id) + 1;
        }
        public class Customized : Api
        {
            public override int GetFirst(int id) => base.GetFirst(id);
        }
        """;
    private const string Client = """
        namespace App;
        class Page
        {
            // GetFirst and GetLast
            string Label = "GetLast";
            int GetFirst(int id) => id;
            int Use(IApi api, Api concrete)
            {
                System.Func<int, int> load = concrete.GetLast;
                var name = nameof(IApi.GetFirst);
                return api.GetFirst(1) + concrete.GetLast(2) + load(3) + GetFirst(4);
            }
        }
        """;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-rename-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    private string Write(string file, string source)
    {
        var path = Path.Combine(_root, file);
        File.WriteAllText(path, source);
        return path;
    }

    [TestCase("App.Api.Get*", "Fetch*", "FetchFirst", "FetchLast")]
    [TestCase("IApi.Get*(int)", "*Async", "FirstAsync", "LastAsync")]
    public async Task Pattern_UpdatesContractsOverridesAndExplicitUsesInOneWritePerFile(
        string selector,
        string destination,
        string first,
        string last)
    {
        var contract = Write("IApi.cs", Contract);
        var implementation = Write("Api.cs", Implementation);
        var client = Write("Page.cs", Client);
        var args = new List<string> { "--summary", "rename", selector, destination, "--expect", "2" };

        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview, Does.Contain("Matched 2 members").And.Contain("declarations: 5, call sites: 4, other uses: 2"));
        Assert.That(preview, Does.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(implementation), Is.EqualTo(Implementation));
        Assert.That(File.ReadAllText(client), Is.EqualTo(Client));

        var output = await TestCli.Run(_root, [.. args, "--apply"], 0);
        Assert.That(output, Does.Contain("Scope includes IApi callers.").And.Contain("renamed 2 members"));
        Assert.That(output, Does.Contain("5 declarations, 4 calls, 2 other uses").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(contract), Is.EqualTo(Contract.Replace("GetFirst", first).Replace("GetLast", last)));
        Assert.That(File.ReadAllText(implementation), Is.EqualTo(Implementation.Replace("GetFirst", first).Replace("GetLast", last)));
        var expected = Client.Replace(".GetFirst", "." + first).Replace(".GetLast", "." + last);
        Assert.That(File.ReadAllText(client), Is.EqualTo(expected));
    }

    [TestCase("callers", 4, 1)]
    [TestCase("references", 6, 2)]
    public async Task Count_GroupsMembersAndPreservesFollowingExactSelectors(string command, int total, int last)
    {
        Write("IApi.cs", Contract);
        Write("Api.cs", Implementation);
        Write("Page.cs", Client);

        var output = await TestCli.Run(_root, [command, "Api.Get*", "--next", "IApi.GetLast", "--count"], 0);

        var expected = $"Api.Get* bound references across 2 members: {total}\nIApi.GetLast bound references: {last}\n";
        Assert.That(output, Is.EqualTo(expected.ReplaceLineEndings()));
    }

    [Test]
    public async Task Pattern_ChangesFieldsAndPropertiesWithoutEditingOtherOwners()
    {
        const string source = """
            class Row
            {
                public int OldId;
                public string OldName { get; set; }
                public int Total => OldId + OldName.Length;
            }
            class Other { public int OldId; }
            """;
        var file = Write("Rows.cs", source);

        await TestCli.Run(_root, ["rename", "Row.Old*", "Current*", "--apply"], 0);

        var expected = source.Replace("Old", "Current").Replace("class Other { public int CurrentId", "class Other { public int OldId");
        Assert.That(File.ReadAllText(file), Is.EqualTo(expected));
    }

    [Test]
    public async Task Pattern_SelectsTheDeclaredSignatureAndWorksBetweenDependentSteps()
    {
        const string source = """
            class A
            {
                int GetOne(int id) => id;
                int GetOne(string id) => 1;
                int GetTwo(int id) => GetOne(id) + GetOne("id");
                int GetZero() => GetTwo(1);
            }
            """;
        var file = Write("A.cs", source);
        var error = await TestCli.Run(_root, ["rename", "A.Get*", "Fetch*", "--preview"], 1);
        Assert.That(error, Does.Contain("Ambiguous").And.Contain("GetOne(int)"));

        await TestCli.Run(_root, ["refactor", "rename", "A", "B", "--then",
            "rename", "B.Get*(int)", "Load*ById", "--expect", "2", "--then",
            "rename", "B.Load*ById", "Read*", "--apply"], 0);

        var expected = source.Replace("class A", "class B").Replace("GetOne(int", "ReadOne(int")
            .Replace("GetTwo", "ReadTwo").Replace("GetOne(id)", "ReadOne(id)");
        Assert.That(File.ReadAllText(file), Is.EqualTo(expected));
    }

    [TestCase("Get*", "Read*")]
    [TestCase("Api.Get*?", "Read*")]
    [TestCase("Api.Get**", "Read*")]
    [TestCase("Api.Get*", "Read")]
    [TestCase("Api.Get*", "Read**")]
    [TestCase("Api.GetFirst", "Read*")]
    [TestCase("Api.Load*", "Read*")]
    [TestCase("Api.Get*", "Get*")]
    [TestCase("Api.Get*", "7*")]
    public async Task InvalidOrEmptyPattern_FailsWithoutWrites(string selector, string replacement)
    {
        var api = Write("Api.cs", Implementation);
        var contract = Write("IApi.cs", Contract);

        var error = await TestCli.Run(_root, ["--summary", "rename", selector, replacement, "--apply"], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("🐻").And.Not.Contain("Unhandled exception"));
        Assert.That(File.ReadAllText(api), Is.EqualTo(Implementation));
        Assert.That(File.ReadAllText(contract), Is.EqualTo(Contract));
    }

    [TestCase("1")]
    [TestCase("0")]
    [TestCase("bad")]
    [TestCase("3")]
    public async Task Pattern_RefusesWrongCountsBeforeWritingAnEarlierStep(string count)
    {
        var api = Write("Api.cs", Implementation);
        Write("IApi.cs", Contract);
        var error = await TestCli.Run(_root, ["refactor", "edit", "Api.cs", "--replace", "1", "42", "--then",
            "rename", "Api.Get*", "Fetch*", "--expect", count, "--apply"], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(api), Is.EqualTo(Implementation));
    }

    [TestCase("int FetchZ() => 1;", "existing identifier")]
    [TestCase("int Use(dynamic api) => api.GetZ();", "unresolved")]
    [TestCase("int Use() => GetZ();\n#if DEBUG\n#endif\n", "conditional compilation")]
    public async Task UnsafeMember_StopsTheEntirePattern(string extra, string reason)
    {
        var source = $"class A {{ int GetA() => 0; int GetZ() => 2; {extra} }}";
        var path = Write("A.cs", source);

        var error = await TestCli.Run(_root, ["rename", "A.Get*", "Fetch*", "--apply"], 1);

        Assert.That(error, Does.Contain(reason));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Pattern_RefusesNewReceiverBindingEvenWhenTheResultWouldBuild()
    {
        const string source = """
            static class Methods
            {
                public static string CustomClean(this string text) => text;
                public static string CustomTrim(this string text) => text + "!";
                public static string Run() => "hello".CustomClean().CustomTrim();
            }
            """;
        var path = Write("Methods.cs", source);

        var error = await TestCli.Run(_root, ["rename", "Methods.Custom*", "*", "--apply"], 1);

        Assert.That(error, Does.Contain("change binding"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_RejectsChangedBindingInTheFirstOfSeveralCallers()
    {
        const string methods = "static class Methods { public static string CustomTrim(this string text) => text + \"!\"; }";
        const string first = "class A { string Clean(string s) => s.CustomTrim(); }";
        const string last = "class Z { string Clean(string s) => s.CustomTrim(); }";
        var declarations = Write("Methods.cs", methods);
        var z = Write("Z.cs", last);
        var a = Write("A.cs", first);

        var error = await TestCli.Run(_root, ["--summary", "rename", "Methods.CustomTrim", "Trim", "--apply"], 1);

        Assert.That(error, Does.Contain("change binding").And.Contain("A.cs:1").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(declarations), Is.EqualTo(methods));
        Assert.That(File.ReadAllText(a), Is.EqualTo(first));
        Assert.That(File.ReadAllText(z), Is.EqualTo(last));
    }

    [Test]
    public async Task Pattern_VisitsPartialDeclarationsOncePerMember()
    {
        const string header = "partial class Api { public partial int GetA(); public int GetB() => GetA(); }";
        const string body = "partial class Api { public partial int GetA() => 10; }";
        var first = Write("Part1.cs", header);
        var second = Write("Part2.cs", body);

        var output = await TestCli.Run(_root, ["--summary", "rename", "Api.Get*", "Fetch*", "--expect", "2", "--apply"], 0);

        Assert.That(output, Does.Contain("renamed 2 members").And.Contain("3 declarations, 1 call").And.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(first), Is.EqualTo(header.Replace("Get", "Fetch")));
        Assert.That(File.ReadAllText(second), Is.EqualTo(body.Replace("Get", "Fetch")));
    }

    [TestCase("callers")]
    [TestCase("references")]
    public async Task PatternCount_ReportsKnownUsesButRejectsIncompleteScope(string command)
    {
        const string source = "class A { void GetA() {} void GetZ() {} void Use(dynamic d) { GetA(); d.GetZ(); } }";
        Write("A.cs", source);

        var output = await TestCli.Run(_root, [command, "A.Get?", "--next", "A.Use", "--count"], 1);

        Assert.That(output, Does.Contain("across 2 members: 1").And.Contain("Search incomplete.").And.Contain("GetZ"));
        Assert.That(output, Does.Not.Contain("A.Use").And.Not.Contain("Call A.cs:"));
    }

    [Test]
    public async Task Pattern_RequiresOneOwnerAndChecksPossibleVisualBasicUses()
    {
        const string source = "namespace First { class Api { int GetOne() => 1; } } namespace Second { class Api { int GetTwo() => 2; } }";
        var path = Write("Apis.cs", source);
        Write("Page.vb", "Class Page\nSub Run(api As First.Api)\napi.GetOne()\nEnd Sub\nEnd Class");

        var owner = await TestCli.Run(_root, ["rename", "Api.Get*", "Fetch*", "--apply"], 1);
        Assert.That(owner, Does.Contain("namespace"));
        var vb = await TestCli.Run(_root, ["rename", "First.Api.Get*", "Fetch*", "--apply"], 1);
        Assert.That(vb, Does.Contain("VB reference"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }
}
