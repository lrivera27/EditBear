using System.Diagnostics;
using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Refactor.AddDependency;

[TestFixture]
public class AddDependencyTests
{
    private const string Service = "namespace App; class Service { public Service(int id) { Save(id); } void Save(int id) {} }";
    private const string Factory = "namespace App; class Factory { Service Create(IClock clock) => new Service(1 /* id */); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-dependency-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string name, string text)
    {
        var file = Path.Combine(_directory, name);
        File.WriteAllText(file, text, Encoding.Unicode);
        return file;
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Shared_PrimaryConstructorsUseOneLocalPerCompositionBlock(string mode, bool apply)
    {
        const string first = "namespace Logic; internal class First(int id) { public int Id => id; }";
        const string second = "namespace Logic; internal class Second() {}";
        const string factory = """
            using Logic;

            class Factory
            {
                void Create()
                {
                    First first = new(id: 1);
                    var second = new Second();
                }

                First Other()
                {
                    return new First(2);
                }
            }
            """;
        var firstPath = Write("First.cs", first);
        var secondPath = Write("Second.cs", second);
        var factoryPath = Write("Factory.cs", factory);
        Write("Scope.cs", "namespace Services; internal class Scope {}");

        var result = await TestCli.Run(_directory,
            ["--summary", "add-dependency", "First", "Second", "--shared", "Services.Scope", mode], 0);

        if (!apply)
        {
            Assert.That(result, Does.Not.Contain("Verified"));
            Assert.That(File.ReadAllText(firstPath), Is.EqualTo(first));
            Assert.That(File.ReadAllText(secondPath), Is.EqualTo(second));
            Assert.That(File.ReadAllText(factoryPath), Is.EqualTo(factory));
            return;
        }

        Assert.That(result, Does.Contain("3 calls").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(firstPath), Does.Contain("First(int id, global::Services.Scope scope)"));
        Assert.That(File.ReadAllText(secondPath), Does.Contain("Second(global::Services.Scope scope)"));
        var updated = File.ReadAllText(factoryPath);
        Assert.That(updated.Split("var scope = new global::Services.Scope();"), Has.Length.EqualTo(3));
        Assert.That(updated, Does.Contain("new(id: 1, scope: scope)").And.Contain("new Second(scope)").And.Contain("new First(2, scope)"));
    }

    [TestCase("class Clock {}", "return new Worker(1);", "class Worker(int id = 0) {}")]
    [TestCase("class Clock {}", "return new Worker(1);", "class Worker(int id) { public Worker() : this(1) {} }")]
    [TestCase("class Clock {}", "return new Worker(1);", "class Worker { public Worker(int id) {} }")]
    [TestCase("class Clock {}", "var clock = 1; return new Worker(clock);", "class Worker(int id) {}")]
    [TestCase("class Clock {}", "return true ? new Worker(1) : null;", "class Worker(int id) {}")]
    [TestCase("class Clock(int i) {}", "return new Worker(1);", "class Worker(int id) {}")]
    [TestCase("class Clock {}", "return new Worker(1);", "class Worker(int id) { int clock; }")]
    public async Task Shared_RejectsUnsafeCompositionBeforeWriting(string dependency, string call, string declaration)
    {
        var factory = $"class Factory {{ Worker Create() {{ {call} }} }}";
        Write("Clock.cs", dependency);
        var worker = Write("Worker.cs", declaration);
        var caller = Write("Factory.cs", factory);

        await TestCli.Run(_directory, ["add-dependency", "Worker", "--shared", "Clock", "--apply"], 1);

        Assert.That(File.ReadAllText(worker), Is.EqualTo(declaration));
        Assert.That(File.ReadAllText(caller), Is.EqualTo(factory));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Shared_CreateAddsOneSiblingAndWiresEveryTarget(string mode, bool apply)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_directory, "Data"));
        var first = Write("Data/Source.cs", "namespace Data;\r\npublic class Source() {}\r\n");
        var second = Write("Output.cs", "namespace Logic; public class Output() {}");
        var factory = Write("Factory.cs", "class Factory { void Run() { var a = new Data.Source(); var b = new Logic.Output(); } }");
        var expected = Path.Combine(folder.FullName, "Policy.cs");
        var before = Directory.GetFiles(_directory, "*.cs", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        List<string> arguments = ["--summary", "add-dependency", "Data.Source", "Output", "--shared", "Policy", "--create", mode];

        var text = await TestCli.Run(_directory, arguments, 0);

        Assert.That(text, Does.Contain("Policy.cs").And.Not.Contain("Use the shared parameter"));
        if (!apply)
        {
            Assert.That(File.Exists(expected), Is.False);
            Assert.That(text, Does.Not.Contain("Verified"));
            foreach (var file in before)
            {
                Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value));
            }

            return;
        }

        Assert.That(text, Does.Contain("Verified 4 files").And.Contain("created and wired Policy into 2 calls"));
        Assert.That(File.ReadAllText(expected), Is.EqualTo("namespace Data;\r\n\r\npublic class Policy\r\n{\r\n}\r\n"));
        Assert.That(File.ReadAllBytes(expected).Take(2), Is.EqualTo(Encoding.Unicode.GetPreamble()));
        Assert.That(File.ReadAllText(first), Does.Contain("Source(global::Data.Policy policy)"));
        Assert.That(File.ReadAllText(second), Does.Contain("Output(global::Data.Policy policy)"));
        var composition = File.ReadAllText(factory);
        Assert.That(composition, Does.Contain("new Data.Source(policy)").And.Contain("new Logic.Output(policy)"));
        Assert.That(composition.Split("var policy = new global::Data.Policy();"), Has.Length.EqualTo(2));

        var files = Directory.GetFiles(_directory, "*.cs", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        await TestCli.Run(_directory, arguments, 1);
        foreach (var file in files)
        {
            Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value));
        }
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Shared_ContextShowsBoundConsumersAndDelegateUses(string mode)
    {
        const string runner = """
            class Runner
            {
                void Run(Source source, Sink sink)
                {
                    var item = source.Get();
                    var ignored = "unrelated";
                    var text = item.Trim();
                    sink.Append(text);
                }
                void Conditional(Source source, Sink sink)
                {
                    var raw = source?.Get();
                    sink?.Append(raw);
                }
                System.Func<string> Bind(Source source)
                {
                    return source.Get;
                }
                void Other(Decoy a, Decoy b)
                {
                    var unrelated = a.Get();
                    b.Append(unrelated);
                }
            }
            class Decoy { public string Get() => ""; public void Append(string s) {} }
            """;
        Write("Runner.cs", runner);
        Write("Source.cs", "class Source() { public string Get() => string.Empty; }");
        Write("Sink.cs", "class Sink() { public void Append(string text) {} }");
        Write("Factory.cs", "class Factory { void Make() { var a = new Source(); var b = new Sink(); } }");

        var result = await TestCli.Run(_directory,
            ["add-dependency", "Source", "Sink", "--shared", "Policy", "--create", "--context", mode], 0);

        Assert.That(result, Does.Contain("shared parameter 'policy'").And.Contain("Runner.cs"));
        Assert.That(result, Does.Contain("class Source(global::Policy policy)").And.Contain("class Sink(global::Policy policy)"));
        Assert.That(result, Does.Contain("public class Policy"));
        Assert.That(result, Does.Contain("var item = source.Get();").And.Contain("var text = item.Trim();"));
        Assert.That(result, Does.Contain("sink.Append(text);").And.Contain("return source.Get;"));
        Assert.That(result, Does.Contain("source?.Get()").And.Contain("sink?.Append(raw)"));
        Assert.That(result, Does.Contain("Complete caller").And.Contain("void Run(Source source, Sink sink)"));
        Assert.That(result, Does.Not.Contain("void Other(").And.Not.Contain("a.Get()"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Runner.cs")), Is.EqualTo(runner));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.EqualTo(mode == "--apply"));
    }

    [TestCase("Config", "--create", "Config.cs", "class Existing {}")]
    [TestCase("Config", "--create", "Original.cs", "namespace App; class Config {}")]
    [TestCase("App.Config", "--create", "Original.cs", "class Existing {}")]
    [TestCase("../Outside", "--create", "Original.cs", "class Existing {}")]
    [TestCase("class", "--create", "Original.cs", "class Existing {}")]
    [TestCase("Config", "--context", "Original.cs", "class Existing {}")]
    [TestCase("Config", "--unknown", "Original.cs", "class Existing {}")]
    public async Task Shared_RejectsConflictingDestinationsInvalidNamesAndImplicitCreation(
        string name,
        string option,
        string existing,
        string source)
    {
        var worker = Write("Worker.cs", "class Worker() {}");
        var factory = Write("Factory.cs", "class Factory { Worker Create() { return new Worker(); } }");
        var retained = Write(existing, source);

        await TestCli.Run(_directory, ["add-dependency", "Worker", "--shared", name, option, "--apply"], 1);

        Assert.That(Directory.GetFiles(_directory, "*.cs"), Has.Length.EqualTo(3));
        Assert.That(File.ReadAllText(worker), Is.EqualTo("class Worker() {}"));
        Assert.That(File.ReadAllText(factory), Is.EqualTo("class Factory { Worker Create() { return new Worker(); } }"));
        Assert.That(File.ReadAllText(retained), Is.EqualTo(source));
    }

    [Test]
    public async Task Shared_CreateRefusesUnsafeFactoryWithoutLeavingTheNewClass()
    {
        const string source = "class Worker() {} class Host { Worker Build(bool flag) { return flag ? new Worker() : null; } }";
        var path = Write("Worker.cs", source);
        var failure = await TestCli.Run(_directory,
            ["add-dependency", "Worker", "--shared", "Policy", "--create", "--context", "--apply"], 1);

        Assert.That(failure, Does.Not.Contain("shared parameter").And.Not.Contain("Verified"));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task Shared_ContextLeavesLargeSourcesOnDiskAndShowsSmallTargets()
    {
        var padding = new string('x', 13_000);
        var source = $"class Large() {{ string Text => \"private-value-{padding}\"; }}";
        var large = Write("Large.cs", source);
        var small = Write("Small.cs", "class Small() {}");
        Write("Factory.cs", "class Factory { void Build() { var x = new Large(); var y = new Small(); } }");
        Write("Policy.cs", "class Policy {}");

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Large", "Small", "--shared", "Policy", "--context", "--preview"], 0);

        Assert.That(output, Does.Contain("Source omitted for Large.cs").And.Not.Contain("private-value"));
        Assert.That(output, Does.Contain("class Small(global::Policy policy)"));
        Assert.That(output, Does.Not.Contain("class Policy {}").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(large), Is.EqualTo(source));
        Assert.That(File.ReadAllText(small), Is.EqualTo("class Small() {}"));
    }

    [TestCase("--create")]
    [TestCase("--context")]
    public async Task Shared_RejectsDuplicateFlagsBeforeWriting(string option)
    {
        const string source = "class Worker() {} class Factory { Worker Make() { return new Worker(); } }";
        var path = Write("Worker.cs", source);

        await TestCli.Run(_directory, ["add-dependency", "Worker", "--shared", "Rule", option, option, "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Rule.cs")), Is.False);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Shared_ContextShowsRelatedCallsAndTypedResultUses(string mode, bool apply)
    {
        Write("Reader.cs", """
            class Reader()
            {
                public Packet Read() => new Packet();
            }
            class Packet { public string Body => ""; }
            class Other { public string Body => ""; }
            """);
        var path = Write("Factory.cs", "class Factory { Reader Make() { return new Reader(); } }");
        const string consumer = """
            class Sink
            {
                private readonly string prefix = "start";
                public Packet Run(Reader reader)
                {
                    return reader.Read();
                }

                public string Format(Packet packet, Other other)
                {
                    var unrelated = prefix.Replace(other.Body, "");
                    var formatted = prefix.Replace(packet.Body, packet.Body);
                    return formatted;
                }
            }
            """;
        Write("Sink.cs", consumer);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", mode], 0);

        Assert.That(output, Does.Contain("return reader.Read();").And.Contain("Sink.cs"));
        Assert.That(output, Does.Contain("prefix = \"start\";"));
        Assert.That(output.Split("var formatted ="), Has.Length.EqualTo(2));
        Assert.That(output, Does.Not.Contain("other.Body").And.Not.Contain("public string Format("));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Sink.cs")), Is.EqualTo(consumer));
        Assert.That(File.ReadAllText(path), Does.Contain(apply ? "return new Reader(policy);" : "return new Reader();"));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.EqualTo(apply));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Shared_ResultSamplesAreBoundedAndRequireContext(bool requestContext)
    {
        Write("Reader.cs", "class Reader() { public Item Read() => new Item(); } class Item { public int Value; }");
        Write("Factory.cs", "class Factory { Reader Build() { return new Reader(); } }");
        var body = Enumerable.Range(1, 100).Select(i => $"var part{i} = System.Math.Abs(item.Value);");
        var source = "class Store { void Keep(Item item) {\n" + string.Join("\n", body) + "\n} }";
        Write("Store.cs", source);
        List<string> command = ["add-dependency", "Reader", "--shared", "Policy", "--create"];
        if (requestContext)
        {
            command.Add("--context");
        }

        command.Add("--preview");
        var output = await TestCli.Run(_directory, command, 0);

        Assert.That(output.Contains("part1 ="), Is.EqualTo(requestContext));
        Assert.That(output, Does.Not.Contain("part100 ="));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
    }

    [Test]
    public async Task Shared_ContextShowsShortRepeatedHelpersOncePerDefinition()
    {
        Write("Reader.cs", "class Reader() { public Item Read() => new Item(); } class Item { public int Value; }");
        Write("Factory.cs", "class Factory { void Build() { var a = new Reader(); var b = new Reader(); } }");
        var padding = new string('x', 2_000);
        Write("Consumer.cs", $$"""
            class Consumer
            {
                static int Scale(int value) => value * 3;
                static int Combine(int first, int next) => first + next;
                static string Large(int index) => "{{padding}}";
                void Keep(Item item)
                {
                    var first = Scale(item.Value);
                    var next = Scale(item.Value);
                    var only = Combine(item.Value, item.Value);
                    var one = Large(item.Value);
                    var two = Large(item.Value);
                }
            }
            """);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--preview"], 0);

        Assert.That(output, Does.Contain("Factory blocks: 1").And.Contain("call sites: 2"));
        Assert.That(output, Does.Contain("var first = Scale(item.Value);").And.Contain("var next = Scale(item.Value);"));
        Assert.That(output.Split("value * 3"), Has.Length.EqualTo(2));
        Assert.That(output, Does.Not.Contain("first + next").And.Not.Contain(padding));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Shared_TestUsageSelectsTwoLiteralCallsAndOneHelper(string mode, bool apply)
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader New() { return new Reader(); } }");
        const string tests = """
            class Operations
            {
                void Unmarked() { Launcher.Call(["read", "ignore unmarked"]); }

                [NUnit.Framework.TestCase("save")]
                void List(string key) { Launcher.Call(["bread", "ignore substring"]); }

                [NUnit.Framework.Test]
                void Read()
                {
                    var file = "sample.txt";
                    Launcher.Call(["read", file]);
                    var after = "skip assertions";
                }

                [FactAttribute]
                void Save() { Launcher.Call(["save", "report.txt"]); }

                [Test]
                void Later() { Launcher.Call(["read", "ignore duplicate"]); }
            }
            """;
        Write("Operations.cs", tests);
        Write("Launcher.cs", "static class Launcher { public static void Call(string[] words) {} }");

        var text = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "read", "save", mode], 0);

        Assert.That(text, Does.Contain("sample.txt").And.Contain("report.txt").And.Contain("Operations.cs"));
        Assert.That(text, Does.Not.Contain("skip assertions").And.Not.Contain("ignore"));
        Assert.That(text.Split("static class Launcher"), Has.Length.EqualTo(2));
        Assert.That(text, Does.Not.Contain("No test invocation"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Operations.cs")), Is.EqualTo(tests));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.EqualTo(apply));
    }

    [Test]
    public async Task Shared_TestUsageBoundsSamplesAndReportsMissingInputs()
    {
        var noise = new string('x', 3_000);
        Write("Reader.cs", "class Reader() {} class Factory { Reader New() { return new Reader(); } }");
        Write("Launcher.cs", $$"""
            static class Launcher
            {
                public static void Call(string key) { var large = "{{noise}}"; }
            }

            class Tests
            {
                [Test] void Check()
                {
                    var setup = "{{noise}}";
                    Launcher.Call("save");
                }
            }
            """);

        var text = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "save", "missing", "--preview"], 0);

        Assert.That(text, Does.Contain("Launcher.Call(\"save\")").And.Contain("No test invocation found for missing"));
        Assert.That(text, Does.Not.Contain(noise).And.Not.Contain("static class Launcher"));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
    }

    private const string CliRunner = """
        namespace Checks;
        internal static class Runner
        {
            public static string CliPath => "sample.exe";
            public static void Call(string[] arguments) {}
        }
        """;

    private const string CliCases = """
        namespace Checks;
        class Existing
        {
            [TestCase("--check")]
            [TestCase("--write")]
            void Exercise(string mode)
            {
                Runner.Call(["import", mode]);
                Runner.Call(["publish", mode]);
            }
        }
        """;

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Shared_TestFixturePlansOneNewFileAndPreservesExistingTests(string mode, bool apply)
    {
        const string reader = "class Reader() {} class Factory { Reader New() { return new Reader(); } }";
        var original = Write("Reader.cs", reader);
        var folder = Directory.CreateDirectory(Path.Combine(_directory, "Checks"));
        var launcher = Write(Path.Combine("Checks", "Runner.cs"), CliRunner);
        var cases = Write(Path.Combine("Checks", "Cases.cs"), CliCases);
        var fixture = Path.Combine(folder.FullName, "ExportChecks.cs");
        var initial = File.ReadAllBytes(launcher);
        File.SetLastWriteTimeUtc(launcher, DateTime.UnixEpoch);
        var saved = File.GetLastWriteTimeUtc(launcher);

        var result = await TestCli.Run(_directory,
            ["--summary", "add-dependency", "Reader", "--shared", "Policy", "--create", "--context",
                "--test-usage", "import", "publish", "--fixture", "ExportChecks", "SAMPLE_SETTING", mode], 0);

        Assert.That(result, Does.Contain("ExportChecks.cs").And.Contain("SAMPLE_SETTING"));
        Assert.That(result, Does.Contain("--check").And.Contain("--write").And.Contain("Run(").And.Contain("InDirectory("));
        Assert.That(result, Does.Not.Contain("sample.exe"));
        Assert.That(File.ReadAllBytes(launcher), Is.EqualTo(initial));
        Assert.That(File.GetLastWriteTimeUtc(launcher), Is.EqualTo(saved));
        Assert.That(result, Does.Not.Contain("Would change Checks" + Path.DirectorySeparatorChar + "Runner.cs"));
        Assert.That(File.ReadAllText(cases), Is.EqualTo(CliCases));
        Assert.That(File.Exists(fixture), Is.EqualTo(apply));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.EqualTo(apply));
        if (!apply)
        {
            Assert.That(result, Does.Not.Contain("Verified"));
            Assert.That(File.ReadAllText(original), Is.EqualTo(reader));
            return;
        }

        var generated = File.ReadAllText(fixture);
        Assert.That(result, Does.Contain("created ExportChecks").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(original), Does.Contain("new Reader(policy)"));
        Assert.That(generated, Does.Contain("namespace Checks;").And.Contain("public class ExportChecks"));
        Assert.That(generated, Does.Contain("Runner.CliPath").And.Contain("SAMPLE_SETTING").And.Contain("// Tests"));
        Assert.That(generated, Does.Not.Contain("SetEnvironmentVariable").And.Not.Contain("NUnit"));
    }

    [TestCase("missing")]
    [TestCase("conflicting file")]
    [TestCase("conflicting type")]
    [TestCase("private path")]
    [TestCase("no path")]
    [TestCase("different helpers")]
    public async Task Shared_TestFixtureFailuresLeaveTheWholeRequestUntouched(string reason)
    {
        const string reader = "class Reader() {} class Factory { Reader New() { return new Reader(); } }";
        var original = Write("Reader.cs", reader);
        var helper = reason switch
        {
            "private path" => CliRunner.Replace("public static string", "private static string"),
            "no path" => CliRunner.Replace("CliPath", "InputPath"),
            _ => CliRunner,
        };
        var cases = reason == "different helpers" ? CliCases.Replace("Runner.Call([\"publish\"", "Other.Call([\"publish\"") : CliCases;
        Write("Cases.cs", cases);
        Write("Runner.cs", helper);
        Write("Other.cs", CliRunner.Replace("class Runner", "class Other"));
        if (reason == "conflicting file")
        {
            Write("ExportChecks.cs", "class Keep {}");
        }

        if (reason == "conflicting type")
        {
            Write("Old.cs", "namespace Checks; class ExportChecks {}");
        }

        var command = reason == "missing" ? "unknown" : "publish";
        var before = Directory.GetFiles(_directory).ToDictionary(file => file, File.ReadAllBytes);

        await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "import", command,
                "--fixture", "ExportChecks", "SAMPLE_SETTING", "--apply"], 1);

        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(before.Keys));
        foreach (var item in before)
        {
            Assert.That(File.ReadAllBytes(item.Key), Is.EqualTo(item.Value));
        }

        Assert.That(File.ReadAllText(original), Is.EqualTo(reader));
    }

    [Test]
    public async Task Shared_TestFixtureRunsWithIsolatedArgumentsEnvironmentAndWorkingDirectory()
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader New() { return new Reader(); } }");
        Write("Runner.cs", CliRunner.Replace("\"sample.exe\"", "typeof(Runner).Assembly.Location"));
        Write("Cases.cs", CliCases);
        await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "import",
                "--fixture", "ExportChecks", "SAMPLE_SETTING", "--apply"], 0);

        // Use the same executable as parent and child. The parent has its own setting
        const string probe = """
                public static async Task<int> Main(string[] args)
                {
                    var value = Environment.GetEnvironmentVariable("SAMPLE_SETTING");
                    if (args.Length > 0)
                    {
                        Console.Write(args[0] + "|" + (value ?? "missing"));
                        Console.Error.Write("|stderr");
                        return File.Exists("marker") && args.Length == 1 ? 7 : 8;
                    }

                    var directory = string.Empty;
                    try
                    {
                        await InDirectory(async root =>
                        {
                            directory = root;
                            File.WriteAllText(Path.Combine(root, "marker"), "ok");
                            var text = await Run(root, "child", 7, "two words");
                            var unset = await Run(root, null, 7, "again");
                            if (text != "two words|child|stderr" || unset != "again|missing|stderr")
                            {
                                throw new Exception(text + unset);
                            }

                            await Run(root, "rejected", 0, "last");
                        });
                        return 1;
                    }
                    catch (InvalidOperationException error) when (error.Message.Contains("last|rejected|stderr"))
                    {
                        var parent = Environment.GetEnvironmentVariable("SAMPLE_SETTING");
                        return parent == "parent" && !Directory.Exists(directory) ? 0 : 2;
                    }
                }
            """;
        var path = Path.Combine(_directory, "ExportChecks.cs");
        var generated = File.ReadAllText(path);
        Write("ExportChecks.cs", generated.Replace("    // Tests", probe));
        Write("Probe.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <WarningsAsErrors>nullable</WarningsAsErrors>
                <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
                <NuGetAudit>false</NuGetAudit>
                <UseAppHost>false</UseAppHost>
              </PropertyGroup>
              <ItemGroup><Compile Remove="Cases.cs" /></ItemGroup>
            </Project>
            """);
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "run", "--project", "Probe.csproj" },
        };
        start.Environment["SAMPLE_SETTING"] = "parent";
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
    }

    [TestCase("--context --fixture Checks MODE")]
    [TestCase("--context --test-usage read --fixture Checks")]
    [TestCase("--context --test-usage read --fixture ../Escaped MODE")]
    [TestCase("--context --test-usage read --fixture class MODE")]
    [TestCase("--context --test-usage read --fixture Checks A=B")]
    [TestCase("--context --test-usage read --fixture Checks A --fixture Second B")]
    [TestCase("--context --test-usage read --fixture Checks A extra")]
    [TestCase("--test-usage read")]
    [TestCase("--context --test-usage")]
    [TestCase("--context --test-usage read read")]
    [TestCase("--context --test-usage read edit save")]
    [TestCase("--context --test-usage read --invalid")]
    public async Task Shared_InvalidTestUsageOptionsChangeNothing(string options)
    {
        const string source = "class Reader() {} class Factory { Reader New() { return new Reader(); } }";
        var reader = Write("Reader.cs", source);
        List<string> command = ["add-dependency", "Reader", "--shared", "Policy", "--create", .. options.Split(' '), "--apply"];

        await TestCli.Run(_directory, command, 1);

        Assert.That(File.ReadAllText(reader), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
    }

    [Test]
    public async Task Shared_TestUsageDoesNotRepeatSetupForTwoCallsInOneMethod()
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader New() { return new Reader(); } }");
        Write("Use.cs", """
            class Tests
            {
                [Fact]
                void Check()
                {
                    var setup = "kept once";
                    Run("read");
                    Run("save");
                }
                void Run(string arg) {}
            }
            """);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "read", "save", "--preview"], 0);

        Assert.That(output.Split("kept once"), Has.Length.EqualTo(2));
        Assert.That(output.Split("Run(\"read\")"), Has.Length.EqualTo(2));
        Assert.That(output, Does.Contain("Run(\"save\")"));
    }

    [TestCase("NUnit.Framework.TestCase", "NUnit.Framework.TestCase")]
    [TestCase("Theory", "InlineData")]
    [TestCase("TestMethod", "DataRow")]
    public async Task Shared_TestUsagePreservesParameterValuesAtTheCall(string marker, string data)
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        var separateMarker = marker == data ? string.Empty : $"[{marker}]";
        var source = $$"""
            class Cases
            {
                [Obsolete("avoid unrelated text")]
                {{separateMarker}}
                [{{data}}("--preview", false)]
                [{{data}}Attribute("--apply", true)]
                void Report(string choice, bool write)
                {
                    var name = "before";
                    Run(["publish", name, choice]);
                    var later = "after";
                }
                void Run(string[] args) {}
            }
            """;
        var cases = Write("Cases.cs", source);

        var result = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "publish", "--preview"], 0);

        Assert.That(result, Does.Contain("Report(string choice, bool write)"));
        Assert.That(result, Does.Contain("\"--preview\", false").And.Contain("\"--apply\", true"));
        Assert.That(result, Does.Contain("Run([\"publish\", name, choice])").And.Contain("var name = \"before\""));
        Assert.That(result, Does.Not.Contain("var later").And.Not.Contain("avoid unrelated text"));
        Assert.That(File.ReadAllText(cases), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Policy.cs")), Is.False);
    }

    [Test]
    public async Task Shared_TestUsageKeepsRowsOnceWhenTheSetupDoesNotFit()
    {
        var noise = new string('x', 3_000);
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        Write("Cases.cs", $$"""
            class Cases
            {
                [TestCase("--dry-run")]
                [TestCase("--commit")]
                void Sync(string operation)
                {
                    var unrelated = "{{noise}}";
                    Run(["pull", operation]);
                    Run(["push", operation]);
                }
                void Run(string[] args) {}
            }
            """);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "pull", "push", "--apply"], 0);

        Assert.That(output.Split("--dry-run"), Has.Length.EqualTo(2));
        Assert.That(output.Split("--commit"), Has.Length.EqualTo(2));
        Assert.That(output, Does.Contain("\"pull\", operation").And.Contain("\"push\", operation"));
        Assert.That(output, Does.Not.Contain(noise));
    }

    [Test]
    public async Task Shared_TestUsageBoundsRowsWithoutHidingSmallCases()
    {
        var noise = new string('x', 3_000);
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        Write("Cases.cs", $$"""
            class Cases
            {
                [TestCase("{{noise}}")]
                [TestCase("--check")]
                void List(string action) => Run("list", action);
                void Run(string command, string action) {}
            }
            """);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "list", "--preview"], 0);

        Assert.That(output, Does.Contain("--check").And.Contain("Run(\"list\", action)"));
        Assert.That(output, Does.Contain("omitted").And.Not.Contain(noise));
    }

    [Test]
    public async Task Shared_TestUsageLimitsRowsAndKeepsCorrelatedArguments()
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        Write("Cases.cs", """
            class Cases
            {
                [TestCase("one", 1), TestCase("two", 2)]
                [TestCase("three", 3)]
                [TestCase("four", 4)]
                [TestCase("five", 5)]
                void Send(string key, int count)
                {
                    SendData("save", count, key);
                }
                void SendData(string verb, int count, string key) {}
            }
            """);

        var result = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "save", "--preview"], 0);

        Assert.That(result, Does.Contain("Send(string key, int count)").And.Contain("SendData(\"save\", count, key)"));
        Assert.That(result.Split("[TestCase("), Has.Length.EqualTo(5));
        Assert.That(result, Does.Contain("\"two\", 2").And.Contain("\"four\", 4").And.Not.Contain("\"five\", 5"));
        Assert.That(result, Does.Contain("omitted"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task Shared_ContextShowsUpdatedFactoryStatementsAfterEarlierInsertions(string mode)
    {
        Write("Reader.cs", "class Reader(int value) {}");
        Write("Writer.cs", "class Writer() {}");
        const string factory = """
            class Factory
            {
                void Build()
                {
                    Reader first = new(value: 1);
                    var second = new Writer();
                }

                Reader More()
                {
                    return new Reader(2);
                }
            }
            """;
        var path = Write("Factory.cs", factory);

        var result = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "Writer", "--shared", "Policy", "--create", "--context", mode], 0);

        Assert.That(result, Does.Contain("Factory blocks: 2").And.Contain("Factory.cs:6  Reader first = new(value: 1, policy: policy);"));
        Assert.That(result, Does.Contain("Factory.cs:7  var second = new Writer(policy);"));
        Assert.That(result, Does.Contain("Factory.cs:13  return new Reader(2, policy);"));
        Assert.That(File.ReadAllText(path).Contains("new Writer(policy)"), Is.EqualTo(mode == "--apply"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Shared_ContextBoundsFactorySamplesWithoutLimitingWiring(bool requestContext)
    {
        Write("Reader.cs", "class Reader(int n) {}");
        var statements = Enumerable.Range(1, 10).Select(i => $"var value{i} = new Reader({i});");
        var factory = "class Factory { void Make() {\n" + string.Join("\n", statements) + "\n} }";
        var path = Write("Factory.cs", factory);
        List<string> command = ["add-dependency", "Reader", "--shared", "Policy", "--create"];
        if (requestContext)
        {
            command.Add("--context");
        }

        command.Add("--apply");
        var output = await TestCli.Run(_directory, command, 0);

        Assert.That(output.Contains("var value1 = new Reader(1, policy)"), Is.EqualTo(requestContext));
        Assert.That(output.Contains("var value8 = new Reader(8, policy)"), Is.EqualTo(requestContext));
        Assert.That(output, Does.Not.Contain("var value9"));
        Assert.That(File.ReadAllText(path), Does.Contain("var value10 = new Reader(10, policy);"));
    }

    [TestCase("NUnit.Framework.SetUp", "TearDownAttribute")]
    [TestCase("TestInitializeAttribute", "TestCleanup")]
    public async Task Shared_TestUsageShowsOneFixtureLifecycleAndTheQualifiedHelper(string setup, string cleanup)
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        Write("Invoke.cs", "namespace Tools { static class Invoke { public static void Run(string arg) {} } }");
        Write("Cases.cs", $$"""
            using Tools;
            namespace Client.Tests;
            class Cases
            {
                string _root = "";
                [{{setup}}] void Before() { _root = "work"; }
                void Unrelated() { _root = "omit this"; }
                [Test] void Read() { Invoke.Run("read"); }
                [Test] void Write() { Invoke.Run("write"); }
                [{{cleanup}}] void After() { _root = ""; }
            }
            """);

        var output = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "read", "write", "--preview"], 0);

        Assert.That(output, Does.Contain("Client.Tests.Cases").And.Contain("Tools.Invoke").And.Not.Contain("omit this"));
        Assert.That(output.Split("void Before()"), Has.Length.EqualTo(2));
        Assert.That(output.Split("void After()"), Has.Length.EqualTo(2));
        Assert.That(output, Does.Contain("Invoke.Run(\"read\")").And.Contain("Invoke.Run(\"write\")"));
    }

    [Test]
    public async Task Shared_TestUsageKeepsSmallLifecycleMethodsAndRowsWhenSetupIsTooLarge()
    {
        Write("Reader.cs", "class Reader() {} class Factory { Reader Make() { return new Reader(); } }");
        var noise = new string('x', 800);
        Write("Cases.cs", $$"""
            class Cases
            {
                [SetUp] void Before() { var large = "{{noise}}"; }
                [TearDown] void Clean() {}
                [TestCase("--dry-run")] void Send(string action) { Run("save", action); }
                void Run(string verb, string action) {}
            }
            """);

        var result = await TestCli.Run(_directory,
            ["add-dependency", "Reader", "--shared", "Policy", "--create", "--context", "--test-usage", "save", "--preview"], 0);

        Assert.That(result, Does.Not.Contain(noise).And.Not.Contain("void Before()"));
        Assert.That(result, Does.Contain("void Clean()").And.Contain("--dry-run").And.Contain("Run(\"save\", action)"));
    }

    [Test]
    public async Task Shared_LongConsumerShowsOnlyBoundCallSitesAndTheirConnectingLocal()
    {
        var unrelated = new string('x', 5_000);
        var source = $$"""
            class Runner
            {
                void Run(Parser parser, Store store)
                {
                    var body = parser.Load();
                    var noise = "{{unrelated}}";
                    var item = body.Trim();
                    store.Save(item);
                }
            }
            """;
        Write("Runner.cs", source);
        Write("Parser.cs", "class Parser() { public string Load() => string.Empty; }");
        Write("Store.cs", "class Store() { public void Save(string text) {} }");
        Write("Factory.cs", "class Factory { void Make() { var a = new Parser(); var b = new Store(); } }");

        var output = await TestCli.Run(_directory,
            ["--summary", "add-dependency", "Parser", "Store", "--shared", "Policy", "--create", "--context", "--apply"], 0);

        Assert.That(output, Does.Contain("Selected caller lines").And.Contain("parser.Load()"));
        Assert.That(output, Does.Contain("var item = body.Trim();").And.Contain("store.Save(item)"));
        Assert.That(output, Does.Not.Contain("var noise").And.Not.Contain(unrelated));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Runner.cs")), Is.EqualTo(source));
    }

    [Test]
    public async Task Shared_MissingSecondClassLeavesEveryFileUntouched()
    {
        const string source = "class Clock {} class First() {} class Build { void Run() { var a = new First(); } }";
        var path = Write("Example.cs", source);

        await TestCli.Run(_directory, ["add-dependency", "First", "Missing", "--shared", "Clock", "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("1", "IClock clock, int id, int count", "source, 1, 2", "clock: source, count: 2, id: 1")]
    [TestCase("2", "int id, IClock clock, int count", "1, source, 2", "count: 2, clock: source, id: 1")]
    public async Task AddDependency_InsertsAtTheSelectedPositionAndPreservesNamedBindings(
        string position,
        string parameters,
        string positional,
        string named)
    {
        const string source = "class Service\n{\n    public Service(int id, int count) { }\n}";
        const string caller = "class Factory { Service A(IClock source) => new Service(1, 2); "
            + "Service B(IClock source) => new(count: 2, id: 1); }";
        Write("IClock.cs", "interface IClock {}");
        var service = Write("Service.cs", source);
        var factory = Write("Factory.cs", caller);
        string[] command = ["add-dependency", "Service", "IClock", "--argument", "source", "--position", position];

        await TestCli.Run(_directory, [.. command, "--preview"], 0);
        Assert.That(File.ReadAllText(service), Is.EqualTo(source));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(caller));

        await TestCli.Run(_directory, [.. command, "--apply"], 0);
        var expected = $"class Service\n{{\n    private readonly IClock _clock;\n    public Service({parameters}) {{ _clock = clock; }}\n}}";
        Assert.That(File.ReadAllText(service), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(caller.Replace("count: 2, id: 1", named).Replace("(1, 2)", $"({positional})")));
    }

    [TestCase("1", "IClock clock, int id", "clock, 1 /* id */")]
    [TestCase(null, "int id, IClock clock", "1, clock /* id */")]
    public async Task AddDependency_DocumentsTheParameterAndUpdatesTheCallerInOneApply(
        string? position,
        string parameters,
        string arguments)
    {
        const string id = "    /// <param name=\"id\">Job number.</param>\r\n";
        const string clock = "    /// <param name=\"clock\">A &amp; B &lt;UTC&gt; &quot;now&quot; &lt;/param&gt;</param>\r\n";
        const string source = "namespace App; class Service\r\n{\r\n" + id + "    public Service(int id) { }\r\n}";
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", source);
        var factory = Write("Factory.cs", Factory);
        var command = new List<string> { "add-dependency", "Service", "IClock", "--argument", "clock" };
        if (position != null)
        {
            command.AddRange(["--position", position]);
        }

        var output = await TestCli.Run(_directory, [.. command, "--param-doc", "A & B <UTC> \"now\" </param>", "--apply"], 0);
        var documentation = position == null ? id + clock : clock + id;
        var expected = "namespace App; class Service\r\n{\r\n    private readonly IClock _clock;\r\n"
            + documentation + $"    public Service({parameters}) {{ _clock = clock; }}\r\n}}";
        Assert.That(output, Does.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expected))));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory.Replace("1 /* id */", arguments)));
    }

    [TestCase("", "Clock")]
    [TestCase("/// <summary>Job</summary>", "Clock")]
    [TestCase("/// <param name=\"other\">Other</param>", "Clock")]
    [TestCase("/// <param name=\"id\">ID</param>", " ")]
    [TestCase("/// <param name=\"id\">ID</param>", "Clock\nextra")]
    [TestCase("/// <param name=\"id\">ID</param>", "Clock\u0001")]
    public async Task AddDependency_RejectsUnsupportedParameterDocsBeforeWriting(string docs, string text)
    {
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", $"namespace App; class Service\n{{\n    {docs}\n    public Service(int id) {{ }}\n}}");
        var factory = Write("Factory.cs", Factory);
        var before = File.ReadAllBytes(service);
        var caller = File.ReadAllBytes(factory);
        var output = await TestCli.Run(_directory,
            ["inject", "Service", "IClock", "--argument", "clock", "--param-doc", text, "--position", "1", "--apply"], 1);

        Assert.That(output, Does.Contain("param").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(before));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(caller));
    }

    [TestCase("0", "public Service(int id) {}", Factory)]
    [TestCase("3", "public Service(int id) {}", Factory)]
    [TestCase("1", "public Service(int id) {} public Service() {}", Factory)]
    [TestCase("1", "public Service(int id) {}", "namespace App; class Other { Service Bad() => new Service(1); }")]
    [TestCase("1", "public Service(int id) {}", "namespace App; class Other { Service Bad(IClock clock, dynamic n) => new Service(n); }")]
    [TestCase("1", "/// <param name=\"id\">Missing end\n    public Service(int id) {}", Factory)]
    [TestCase("1", "/// <param name=\"other\">Other</param>\n    public Service(int id) {}", Factory)]
    [TestCase("1", "/// <param name=\"id\">A</param>\n    /// <param name=\"id\">B</param>\n    public Service(int id) {}", Factory)]
    public async Task AddDependency_InvalidPositionConstructorDocumentationOrCallerLeavesAllBytesIntact(
        string position,
        string members,
        string caller)
    {
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", $"namespace App; class Service\n{{\n    {members}\n}}");
        var factory = Write("Factory.cs", caller);
        var beforeService = File.ReadAllBytes(service);
        var beforeFactory = File.ReadAllBytes(factory);

        var error = await TestCli.Run(_directory,
            ["add-dependency", "Service", "IClock", "--argument", "clock", "--position", position, "--apply"], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(beforeService));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(beforeFactory));
    }

    [TestCase("add-dependency", "--preview", false)]
    [TestCase("add-dependency", "--apply", true)]
    [TestCase("inject", "--apply", true)]
    public async Task AddDependency_UpdatesConstructorAndTypedCallersTogether(string command, string mode, bool apply)
    {
        Write("IClock.cs", "namespace App; interface IClock { }");
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write("Other.cs", "namespace App; class Other { readonly Service _service; Other(IClock clock) { _service = new Service(2); } } // new Service(2)");
        var output = await TestCli.Run(_directory, [command, "Service", "IClock", "--argument", "clock", mode], 0);

        Assert.That(output, Does.Contain("constructors: 1, call sites: 2"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(apply));
        var updated = Service.Replace("public Service(int id) {", "private readonly IClock _clock; public Service(int id, IClock clock) { _clock = clock;");
        Assert.That(File.ReadAllText(service), Is.EqualTo(apply ? updated : Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(apply ? Factory.Replace("1 /*", "1, clock /*") : Factory));
        Assert.That(File.ReadAllBytes(factory).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), Is.True);
        Assert.That(File.ReadAllText(other), Does.EndWith(apply ? "(2, clock); } } // new Service(2)" : "(2); } } // new Service(2)"));
    }

    [Test]
    public async Task AddDependency_CreatesConstructorAndUpdatesTwoFactoriesInItsFile()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "App"));
        Write("App/IClock.cs", "interface IClock { }");
        var service = Write("App/Service.cs", "class Service\r\n{\r\n    static Service Create(IClock source, bool flag) => flag ? new Service() : new Service();\r\n}");
        Write("Outside.cs", "class Service {}");

        var output = await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "source", "--root", "App", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(service), Does.Contain("flag ? new Service(source) : new Service(source);")
            .And.Contain("public Service(IClock clock)\r\n    {\r\n        _clock = clock;"));
    }

    [TestCase("partial class Service { public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id) {} public Service() {} }")]
    [TestCase("class Service { IClock _clock; public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id = 0) {} }")]
    public async Task AddDependency_DoesNotChangeEarlierCallersWhenConstructorPlanningFails(string declaration)
    {
        Write("IClock.cs", "namespace App; interface IClock { }");
        var factory = Write("Factory.cs", Factory);
        var service = Write("Service.cs", "namespace App; " + declaration);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(service), Is.EqualTo("namespace App; " + declaration));
    }

    [TestCase("class Other { Service Run() => new Service(1); }")]
    [TestCase("class Other { Service Run(object clock) => new Service(1); }")]
    [TestCase("class Other { Service Run(IClock clock) => new Service(); }")]
    [TestCase("class Other { Service Run<IClock>(IClock clock) => new Service(1); }")]
    [TestCase("class Other : Service { Other() : base(1) {} }")]
    [TestCase("using S = App.Service; class Other { S Run() => new S(1); }")]
    [TestCase("static class IClock {}")]
    [TestCase("interface IClock<T> {}")]
    [TestCase("file interface IClock {}")]
    [TestCase("namespace Nested { interface IClock {} }")]
    [TestCase("class Service {}")]
    [TestCase("Return New SERVICE(1)", "Other.vb")]
    public async Task AddDependency_RefusesUnresolvedReferencesBeforeAnyWrite(string extra, string name = "Other.cs")
    {
        if (!extra.Contains("interface IClock") && !extra.Contains("class IClock"))
        {
            Write("IClock.cs", "namespace App; interface IClock { }");
        }

        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write(name, "namespace App; " + extra);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(other), Is.EqualTo("namespace App; " + extra));
    }

    [TestCase("Service Run(IClock clock) => new(1);", "new(1, clock)")]
    [TestCase("Service Run(IClock clock) => new Service(id: 1);", "new Service(id: 1, clock: clock)")]
    [TestCase("object Run(IClock clock) => new App.Service(1);", "new App.Service(1, clock)")]
    [TestCase("object Run(IClock clock) => () => new Service(1);", "() => new Service(1, clock)")]
    [TestCase("object Run(IClock source) { var clock = source; return new Alias(1); }", "new Alias(1, clock)")]
    public async Task AddDependency_ResolvesOtherNamespacesAndInferredCreations(string method, string expected)
    {
        Write("Service.cs", Service);
        Write("IClock.cs", "namespace App; interface IClock { }");
        var caller = Write("Factory.cs", $"using App; using Alias = App.Service; namespace Front; class Factory {{ {method} }}");

        await TestCli.Run(_directory, ["add-dependency", "App.Service", "IClock", "--argument", "clock", "--apply"], 0);

        Assert.That(File.ReadAllText(caller), Does.Contain(expected));
    }

    [Test]
    public async Task AddDependency_ForwardsOneReadablePropertyAtEachBoundConstruction()
    {
        Write("IClock.cs", "namespace App; interface IClock {} class Holder<T>(T value) { public T Object => value; }");
        var service = Write("Service.cs", Service);
        const string source = "namespace App; class Factory { readonly Holder<IClock> source; "
            + "Factory(Holder<IClock> source) { this.source = source; First = new Service(1); } "
            + "Service First; Service Second() => new(id: 2); }";
        var factory = Write("Factory.cs", source);
        string[] command = ["add-dependency", "Service", "IClock", "--argument", "source.Object", "--position", "1"];

        await TestCli.Run(_directory, [.. command, "--preview"], 0);
        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(source));

        var output = await TestCli.Run(_directory, [.. command, "--apply"], 0);
        Assert.That(output, Does.Contain("call sites: 2").And.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllText(service), Does.Contain("Service(IClock clock, int id) { _clock = clock;"));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(source.Replace("new Service(1)", "new Service(source.Object, 1)")
            .Replace("new(id: 2)", "new(clock: source.Object, id: 2)")));
    }

    [TestCase("public object Clock { get; }")]
    [TestCase("public IClock Clock { private get; set; }")]
    [TestCase("public static IClock Clock { get; }")]
    [TestCase("public dynamic Clock { get; }")]
    [TestCase("public IClock Clock;")]
    [TestCase("public IClock Clock() => null;", "context.Clock()")]
    [TestCase("public Context Inner { get; }", "context.Inner.Clock")]
    public async Task AddDependency_RefusesUnsupportedPropertyArgumentsBeforeWriting(string member, string argument = "context.Clock")
    {
        Write("IClock.cs", "namespace App; interface IClock {} class Context { public IClock Clock { get; } }");
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", $"namespace App; class Other {{ {member} }} class Factory {{ "
            + "Service A(Context context) => new(1); Service B(Other context) => new(2); }");
        var before = File.ReadAllBytes(factory);

        var output = await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", argument, "--apply"], 1);
        Assert.That(output, Does.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(before));
        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
    }

    [Test]
    public async Task AddDependency_RequiresAResolvableDependency()
    {
        var service = Write("Service.cs", Service);
        Write("Factory.cs", Factory);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
    }
}
