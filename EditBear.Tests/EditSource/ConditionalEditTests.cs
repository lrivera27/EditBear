using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class ConditionalEditTests
{
    private const string Contract = "class Api { public int Read(int id) => id; }";
    private const string Pending = "class Pending { public int Count => 1; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-branches-").FullName;
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_root, "Api.cs"), Contract);
        File.WriteAllText(Path.Combine(_root, "Pending.cs"), Pending);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Edit_ValidatesAnUnconditionalTargetInAllCallerConfigurations(string mode, bool apply)
    {
        const string caller = "class Client {\n#if A && B || C && !D\nint Get() => new Api().Read(2);\n#endif\n}";
        var path = Path.Combine(_root, "Client.cs");
        File.WriteAllText(path, caller);

        var result = await TestCli.Run(_root, ["edit", "Api.cs", "--in", "Read", "--replace", "id", "id + 1", mode], 0);

        Assert.That(result, Does.Contain(apply ? "Changed" : "Would change"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Api.cs")), Is.EqualTo(apply ? Contract.Replace("=> id", "=> id + 1") : Contract));
        Assert.That(File.ReadAllText(path), Is.EqualTo(caller));
    }

    [TestCase("#if A && B && C && D")]
    [TestCase("#if A\n#elif B && !C")]
    [TestCase("#if OUTER\n#if INNER", "\n#endif")]
    [TestCase("#if !A")]
    public async Task Edit_NewErrorInOneConfigurationRefusesTheEntireBatch(string condition, string end = "")
    {
        var caller = $"class Client {{\n{condition}\nint Get() => new Api().Read(2);\n#endif{end}\n}}";
        File.WriteAllText(Path.Combine(_root, "Client.cs"), caller);

        var result = await TestCli.Run(_root,
            ["edit", "Pending.cs", "--replace", "1", "2", "--next", "Api.cs", "--replace", "Read", "Fetch", "--apply"], 1);

        Assert.That(result, Does.Contain("CS1061").And.Contain("Client.cs"));
        AssertUnchanged();
    }

    [TestCase("#if A\nclass Extra {}\n#endif")]
    [TestCase("#if OUTER\n#if INNER\nclass Inside {}\n#endif\n#endif")]
    public async Task Edit_FileWideReplacementChecksTheUnconditionalPartOfAConditionalTarget(string conditional)
    {
        var path = Path.Combine(_root, "Api.cs");
        var original = Contract + "\n" + conditional;
        File.WriteAllText(path, original);

        await TestCli.Run(_root, ["edit", "Api.cs", "--replace", "=> id", "=> id + 1", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo(original.Replace("=> id", "=> id + 1")));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Edit_ChecksReplacementsAcrossMutuallyExclusiveDeclarations(string mode, bool apply)
    {
        const string source = "#if A\n" + Contract + "\n#elif B\n" + Contract + "\n#else\n" + Contract + "\n#endif";
        const string caller = "#if B\nclass Client { int Get() => new Api().Read(1); }\n#endif";
        var api = Path.Combine(_root, "Api.cs");
        var client = Path.Combine(_root, "Client.cs");
        File.WriteAllText(api, source);
        File.WriteAllText(client, caller);

        await TestCli.Run(_root, ["edit", "Api.cs", "--replace=3", "Read", "Fetch",
            "--next", "Client.cs", "--replace", "Read", "Fetch", mode], 0);

        Assert.That(File.ReadAllText(api), Is.EqualTo(apply ? source.Replace("Read", "Fetch") : source));
        Assert.That(File.ReadAllText(client), Is.EqualTo(apply ? caller.Replace("Read", "Fetch") : caller));
    }

    [TestCase("MissingName", "CS0103")]
    [TestCase("id +", "syntax")]
    public async Task Edit_AnInactiveDeclarationMustRemainValid(string updated, string reason)
    {
        const string source = "#if A && B\n" + Contract + "\n#endif";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_root, ["edit", "Pending.cs", "--replace", "1", "2",
            "--next", "Api.cs", "--replace", "=> id", "=> " + updated, "--apply"], 1);

        Assert.That(error, Does.Contain(reason));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Pending.cs")), Is.EqualTo(Pending));
    }

    [TestCase("#if A", "#if B")]
    [TestCase("#if A", "#define B\n#if A")]
    [TestCase("=> id;", "=> id;\n#if B\n#endif\n")]
    public async Task Edit_ChangingDirectivesRefusesTheWholeBatch(string original, string updated)
    {
        const string source = "#if A\n" + Contract + "\n#endif";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_root, ["edit", "Pending.cs", "--replace", "1", "2",
            "--next", "Api.cs", "--replace", original, updated, "--apply"], 1);

        Assert.That(error, Does.Contain("conditional compilation").Or.Contain("Invalid C# edit"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Pending.cs")), Is.EqualTo(Pending));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Edit_CannotIntroduceAnUncheckedConditional(bool existingCaller)
    {
        if (existingCaller)
        {
            File.WriteAllText(Path.Combine(_root, "Client.cs"), "#if FEATURE\nclass Extra {}\n#endif");
        }

        var error = await TestCli.Run(_root, ["edit", "Pending.cs", "--replace", "1", "2",
            "--next", "Api.cs", "--replace", Contract, "#if OTHER\n" + Contract + "\n#endif", "--apply"], 1);

        Assert.That(error, Does.Contain("conditional compilation"));
        AssertUnchanged();
    }

    [Test]
    public async Task Edit_CannotRemoveAnEntireCondition()
    {
        const string source = "#if A\n" + Contract + "\n#endif";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_root, ["edit", "Api.cs", "--replace", source, Contract, "--apply"], 1);

        Assert.That(error, Does.Contain("conditional compilation"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Edit_InactiveOverloadsMakeMethodScopeAmbiguous()
    {
        const string source = Contract + "\n#if A\nclass Extra { int Read(int id) => id; }\n#endif";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_root, ["edit", "Api.cs", "--in", "Read", "--replace", "id", "id + 1", "--apply"], 1);

        Assert.That(error, Does.Contain("preprocessor directives"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Edit_UnreachableElseIsNeverAcceptedAsChecked()
    {
        const string source = "#define LOCAL\n#if LOCAL\n" + Contract + "\n#else\nclass Dead { int Get() => 7; }\n#endif";
        var path = Path.Combine(_root, "Api.cs");
        File.WriteAllText(path, source);

        var error = await TestCli.Run(_root, ["edit", "Api.cs", "--replace", "=> 7", "=> 8", "--apply"], 1);

        Assert.That(error, Does.Contain("unreachable"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("Api.cs", "#if false\nclass Extra {}\n#endif")]
    [TestCase("Api.cs", "#if A && !A\nclass Extra {}\n#endif")]
    [TestCase("Api.cs", "#if A\nclass Extra {}\n#elif A\nclass Other {}\n#endif")]
    [TestCase("Client.cs", "#if A || B || C || D || E\nclass Extra {}\n#endif")]
    [TestCase("Client.cs", "#if A\nclass MissingBrace {\n#endif")]
    public async Task Edit_IncompleteCoverageRefusesTheBatch(string file, string code)
    {
        var path = Path.Combine(_root, file);
        var original = file == "Api.cs" ? Contract + "\n" + code : code;
        File.WriteAllText(path, original);

        var result = await TestCli.Run(_root,
            ["edit", "Pending.cs", "--replace", "1", "2", "--next", "Api.cs", "--replace", "=> id", "=> id + 1", "--apply"], 1);

        Assert.That(result, Does.Contain("conditional compilation"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Pending.cs")), Is.EqualTo(Pending));
    }

    [Test]
    public async Task Edit_MultipleFailingConfigurationsReportTheEarliestSymbolSet()
    {
        const string caller = """
            class Client
            {
            #if A && !B
                int First() => new Api().Read(2);
            #elif B || C || D
                int Next() => new Api().Read(3);
            #endif
            }
            """;
        File.WriteAllText(Path.Combine(_root, "Client.cs"), caller);

        var error = await TestCli.Run(_root, ["edit", "Api.cs", "--replace", "Read", "Fetch", "--apply"], 1);

        Assert.That(error, Does.Contain("with A defined").And.Contain("Client.cs(4,").And.Contain("CS1061"));
        AssertUnchanged();
    }

    [Test]
    public async Task Edit_AnExistingDiagnosticInOneBranchCannotHideAnotherInADifferentBranch()
    {
        const string first = "#if FEATURE\nclass Client { int Get() => new Api().Read(2); }\n#endif";
        const string second = "#if !FEATURE\nclass Client { int Get() => new Api().Fetch(2); }\n#endif";
        File.WriteAllText(Path.Combine(_root, "First.cs"), first);
        File.WriteAllText(Path.Combine(_root, "Second.cs"), second);

        var result = await TestCli.Run(_root, ["edit", "Api.cs", "--replace", "Read", "Fetch", "--apply"], 1);

        Assert.That(result, Does.Contain("CS1061").And.Contain("First.cs"));
        AssertUnchanged();
    }

    [TestCase("int Read(int id) => id + 1;", true)]
    [TestCase("long Read(int id) => id;", false)]
    public async Task Edit_LargeConditionalProjectChecksExistingErrorsAndUnconditionalCallers(string method, bool valid)
    {
        var api = Path.Combine(_root, "Api.cs");
        var source = $"#if FEATURE\n{Contract}\n#else\nclass Api {{ public int Read(int x) => x; }}\n#endif";
        var replacement = $"class Api {{ public {method} }}";
        File.WriteAllText(api, source);
        File.WriteAllText(Path.Combine(_root, "Existing.cs"), "#if FEATURE\nclass Existing { int Value => Missing; }\n#endif");
        File.WriteAllText(Path.Combine(_root, "Client.cs"), "class Client { int Get() => new Api().Read(2); }");
        for (var index = 0; index < 160; index++)
        {
            var path = Path.Combine(_root, $"Policy{index}.cs");
            File.WriteAllText(path, $"#if FEATURE\nclass Policy{index} {{ long Get() => new Api().Read(3); }}\n#endif");
        }

        var result = await TestCli.Run(_root, ["edit", "Pending.cs", "--replace", "1", "2",
            "--next", "Api.cs", "--replace", Contract, replacement, "--apply"], valid ? 0 : 1);

        var pending = File.ReadAllText(Path.Combine(_root, "Pending.cs"));
        Assert.That(File.ReadAllText(api), Is.EqualTo(valid ? source.Replace(Contract, replacement) : source));
        Assert.That(pending, Is.EqualTo(valid ? Pending.Replace("1", "2") : Pending));
        if (!valid)
        {
            Assert.That(result, Does.Contain("FEATURE").And.Contain("CS0266").And.Contain("Client.cs").And.Not.Contain("Missing"));
        }
    }

    [Test]
    public async Task Edit_SemanticRenameStillRequiresCompleteCoverage()
    {
        const string original = "class Item { int Total() { var sum = 0; return sum; } }";
        var path = Path.Combine(_root, "Item.cs");
        File.WriteAllText(path, original);
        File.WriteAllText(Path.Combine(_root, "Other.cs"), "#if FEATURE\nclass Extra {}\n#endif");

        var error = await TestCli.Run(_root, ["edit", "Item.cs", "--in", "Total", "--rename", "sum", "subtotal", "--apply"], 1);

        Assert.That(error, Does.Contain("conditional compilation"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    private void AssertUnchanged()
    {
        Assert.That(File.ReadAllText(Path.Combine(_root, "Api.cs")), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Pending.cs")), Is.EqualTo(Pending));
    }
}
