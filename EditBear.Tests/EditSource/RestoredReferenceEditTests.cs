using System.Diagnostics;
using System.Text.Json.Nodes;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class RestoredReferenceEditTests
{
    private const string CallerProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
          <ItemGroup><ProjectReference Include="../Contracts/Contracts.csproj" /></ItemGroup>
        </Project>
        """;
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <IsTestProject>true</IsTestProject>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="NUnit" Version="4.3.2" />
            <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
            <PackageReference Include="NUnit3TestAdapter" Version="5.0.0" PrivateAssets="all" />
            <ProjectReference Include="../Contracts/Contracts.csproj" />
          </ItemGroup>
        </Project>
        """;
    private const string Contract = "public class Invoice { public int Id { get; set; } public void Post(int count) { } }";
    private const string Broken = "using NUnit.Framework;\npublic class Specs\n{\n    [Test] public void Old() => new Invoice().Post();\n}\n";
    private const string Pending = "class Pending { public int Id = 1; }";
    private const string Method = "[Test] public void Added() { Assert.That(new Invoice().Id, Is.Zero); }";
    private string _root = string.Empty;
    private string _specs = string.Empty;
    private string _project = string.Empty;
    private string _contract = string.Empty;
    private string _assets = string.Empty;
    private string _snapshot = string.Empty;
    private string _restored = string.Empty;

    [OneTimeSetUp]
    public async Task RestoreWithoutBuilding()
    {
        _root = Directory.CreateTempSubdirectory("editbear-restored-").FullName;
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
        var contracts = Directory.CreateDirectory(Path.Combine(_root, "Contracts"));
        _specs = Directory.CreateDirectory(Path.Combine(_root, "Specs")).FullName;
        _project = Path.Combine(_specs, "Specs.csproj");
        _contract = Path.Combine(contracts.FullName, "Invoice.cs");
        _assets = Path.Combine(_specs, "obj", "project.assets.json");
        _snapshot = Path.Combine(_specs, "obj", "EditBear.references.json");
        File.WriteAllText(Path.Combine(contracts.FullName, "Contracts.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        File.WriteAllText(_project, Project);

        await Restore(_project);
        _restored = File.ReadAllText(_assets);
    }

    private async Task Restore(string project)
    {
        // The SDK brings identical DLLs via TestHost and ObjectModel. All packages are already restored for this suite
        var feed = Directory.CreateDirectory(Path.Combine(_root, "empty"));
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Keep reusable MSBuild workers from holding the redirected streams open after restore
            ArgumentList = { "restore", project, "-m:1", "--source", feed.FullName, "-p:NuGetAudit=false" },
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
    }

    [OneTimeTearDown]
    public void CleanUp()
    {
        Directory.Delete(_root, recursive: true);
    }

    [SetUp]
    public void ResetFiles()
    {
        File.Delete(_snapshot);
        File.WriteAllText(_assets, _restored);
        File.WriteAllText(_project, Project);
        File.WriteAllText(_contract, Contract);
        File.WriteAllText(Path.Combine(_specs, "Specs.cs"), Broken);
        File.WriteAllText(Path.Combine(_specs, "Pending.cs"), Pending);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Repair_UsesRestoredPackagesAndCurrentSiblingSources(bool strict, bool fromProject)
    {
        var preview = await Run(strict, fromProject, Method, "--preview", 0);

        Assert.That(preview, Does.Contain("Would change"));
        AssertUnchanged();

        var result = await Run(strict, fromProject, Method, "--apply", 0);

        Assert.That(result, Does.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(Path.Combine(_specs, "Specs.cs")), Does.Contain("Post(4)").And.Contain(Method));
        Assert.That(File.ReadAllText(Path.Combine(_specs, "Pending.cs")), Does.Contain("Id = 2"));
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
        Assert.That(File.ReadAllText(_assets), Is.EqualTo(_restored));
        Assert.That(Directory.GetFiles(_root, "*.dll", SearchOption.AllDirectories), Is.Empty);
    }

    [TestCase(3)]
    [TestCase(4)]
    public async Task StrictCheck_ResolvesBothSupportedAssetsFormats(int version)
    {
        var data = JsonNode.Parse(_restored) ?? throw new InvalidOperationException();
        data["version"] = version;
        File.WriteAllText(_assets, data.ToJsonString());

        var preview = await Run(true, false, Method, "--preview", 0);

        Assert.That(preview, Does.Contain("Would change"));
        AssertUnchanged();
    }

    [TestCase(false, "Invoice().Missing", "CS1061")]
    [TestCase(true, "Invoice().Missing", "CS1061")]
    [TestCase(false, "Invoice().Id", "CS0122")]
    [TestCase(true, "Invoice().Id", "CS0122")]
    public async Task Repair_ChecksTheSiblingApiBeforeWritingAnyGroup(bool strict, string access, string diagnostic)
    {
        if (diagnostic == "CS0122")
        {
            File.WriteAllText(_contract, Contract.Replace("public int Id", "internal int Id"));
        }

        var error = await Run(strict, false, Method.Replace("Invoice().Id", access), "--apply", 1);

        Assert.That(error, Does.Contain(diagnostic).And.Not.Contain("CS0246").And.Not.Contain("Verified"));
        AssertUnchanged();
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(true, false)]
    public async Task Batch_ValidatesTheCallerAgainstThePlannedContract(bool callerFirst, bool matchingCall)
    {
        var contract = new List<string> { "Contracts/Invoice.cs", "--replace", "void Post(", "void Charge(" };
        var call = matchingCall ? "Charge(2)" : "Post(2)";
        var caller = new List<string> { "Specs/Specs.cs", "--replace", "Post()", call };
        var first = callerFirst ? caller : contract;
        var second = callerFirst ? contract : caller;

        var result = await TestCli.Run(_root, ["--summary", "edit", .. first, "--next", .. second, "--apply"], matchingCall ? 0 : 1);

        if (!matchingCall)
        {
            Assert.That(result, Does.Contain("CS1061").And.Not.Contain("Verified"));
            Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
            AssertUnchanged();
            return;
        }

        Assert.That(result, Does.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract.Replace("void Post(", "void Charge(")));
        Assert.That(File.ReadAllText(Path.Combine(_specs, "Specs.cs")), Is.EqualTo(Broken.Replace("Post()", call)));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Repair_ResolvesUnconditionalNamespaceImportsFromTheNUnitTemplate(string mode, bool apply)
    {
        var project = Project.Replace("</TargetFramework>", "</TargetFramework><LangVersion>latest</LangVersion>")
            .Replace("</Project>", """<ItemGroup><Using Include="NUnit.Framework" /></ItemGroup></Project>""");
        var source = Broken.Replace("using NUnit.Framework;", string.Empty);
        File.WriteAllText(_project, project);
        File.WriteAllText(Path.Combine(_specs, "Specs.cs"), source);

        await Run(true, true, Method, mode, 0);

        var updated = File.ReadAllText(Path.Combine(_specs, "Specs.cs"));
        Assert.That(updated.Contains(Method), Is.EqualTo(apply));
        Assert.That(updated, Does.Not.Contain("using NUnit"));
    }

    [Test]
    public async Task Net8_ChecksAgainstTheInstalledPackWithoutBorrowingNewerRuntimeTypes()
    {
        RequireNet8Pack();

        var directory = Directory.CreateDirectory(Path.Combine(_root, "Older")).FullName;
        var project = Path.Combine(directory, "Older.csproj");
        var source = Path.Combine(directory, "Older.cs");
        const string original = "using NUnit.Framework; public class Tests { }";
        File.WriteAllText(project, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="NUnit" Version="4.3.2" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(source, original);
        await Restore(project);
        var args = new List<string> { "edit", "--project-references", "Older.cs", "--add-method" };

        var result = await TestCli.Run(directory,
            [.. args, "[Test] public void NewApi() { _ = new System.Threading.Lock(); }", "--apply"], 1);

        Assert.That(result, Does.Contain("CS0234").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(source), Is.EqualTo(original));

        await TestCli.Run(directory, [.. args, "[Test] public void Works() { Assert.Pass(); }", "--apply"], 0);
        Assert.That(File.ReadAllText(source), Does.Contain("void Works()"));
    }

    [TestCase("System.Threading.Lock", "CS0234")]
    [TestCase("NUnit.Framework.TestAttribute", "CS0246")]
    public async Task Batch_KeepsEachFrameworkAndTheProjectPackagesSeparate(string type, string diagnostic)
    {
        RequireNet8Pack();
        var folder = Directory.CreateTempSubdirectory("editbear-mixed-");
        try
        {
            const string source = "public class Api { }";
            var files = new List<string>();
            var projects = new List<string>();
            var names = new List<string> { "Specs", "Modern", "Library" };
            foreach (var name in names)
            {
                var directory = folder.CreateSubdirectory(name);
                var target = name == "Modern" ? "net10.0" : "net8.0";
                var package = name == "Library"
                    ? string.Empty
                    : """<ItemGroup><PackageReference Include="NUnit" Version="4.3.2" /></ItemGroup>""";
                var project = $"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <PropertyGroup><TargetFramework>{target}</TargetFramework></PropertyGroup>
                      {package}
                    </Project>
                    """;
                File.WriteAllText(Path.Combine(directory.FullName, $"{name}.csproj"), project);
                var path = Path.Combine(directory.FullName, "Api.cs");
                File.WriteAllText(path, source);
                files.Add(path);
                projects.Add($"""<Project Path="{name}/{name}.csproj" />""");
            }

            var solution = Path.Combine(folder.FullName, "Mixed.slnx");
            File.WriteAllText(solution, $"<Solution>{string.Join("", projects)}</Solution>");
            await Restore(solution);
            var args = new List<string>
            {
                "--summary", "edit", "Specs/Api.cs", "--add-method", "[NUnit.Framework.Test] public void Check() { }",
                "--next", "Modern/Api.cs", "--add-method", "public System.Threading.Lock Gate() => new();",
                "--next", "Library/Api.cs", "--add-method", $"public {type} Use() => new();", "--apply",
            };

            var refused = await TestCli.Run(folder.FullName, args, 1);

            Assert.That(refused, Does.Contain(diagnostic).And.Contain("Library").And.Not.Contain("Verified"));
            Assert.That(files.Select(File.ReadAllText), Is.All.EqualTo(source));

            args[^2] = "public int Use() => 1;";
            var result = await TestCli.Run(folder.FullName, args, 0);

            Assert.That(result, Does.Contain("Verified 3 files"));
            Assert.That(File.ReadAllText(files[0]), Does.Contain("[NUnit.Framework.Test]"));
            Assert.That(File.ReadAllText(files[1]), Does.Contain("System.Threading.Lock"));
            Assert.That(File.ReadAllText(files[2]), Does.Contain("int Use()"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void RequireNet8Pack()
    {
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var root = new DirectoryInfo(runtime).Parent?.Parent?.Parent;
        var packs = Path.Combine(root?.FullName ?? string.Empty, "packs", "Microsoft.NETCore.App.Ref");
        if (root == null || !Directory.Exists(packs) || Directory.GetDirectories(packs, "8.0.*").Length != 1)
        {
            Assert.Ignore("This test needs one installed .NET 8 targeting pack.");
        }
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public async Task Net8_ValidatesTheEditedSiblingBody(bool includeCaller, bool keepSiblingAssets)
    {
        RequireNet8Pack();
        var folder = Directory.CreateTempSubdirectory("editbear-pack-");
        try
        {
            var library = folder.CreateSubdirectory("Library");
            var caller = folder.CreateSubdirectory("Caller");
            var source = Path.Combine(library.FullName, "Api.cs");
            var owner = Path.Combine(caller.FullName, "Consumer.cs");
            var project = Path.Combine(caller.FullName, "Caller.csproj");
            const string original = "public class Api { public void Run() { } }";
            const string call = "class App { void Old() => new Api().Run(); }";
            const string sdk = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>""";
            File.WriteAllText(source, original);
            File.WriteAllText(owner, call);
            File.WriteAllText(Path.Combine(library.FullName, "Library.csproj"), sdk + "</Project>");
            File.WriteAllText(project, sdk + """<ItemGroup><ProjectReference Include="../Library/Library.csproj" /></ItemGroup></Project>""");
            await Restore(project);
            if (!keepSiblingAssets)
            {
                File.Delete(Path.Combine(library.FullName, "obj", "project.assets.json"));
            }

            var args = new List<string> { "edit" };
            if (includeCaller)
            {
                args.AddRange(["Caller/Consumer.cs", "--replace", "Old()", "New()", "--next"]);
            }

            args.AddRange(["Library/Api.cs", "--replace", "Run() { }", "Run() { _ = new System.Threading.Lock(); }", "--apply"]);
            var error = await TestCli.Run(folder.FullName, args, 1);

            Assert.That(error, Does.Contain("CS0234").And.Not.Contain("Verified"));
            Assert.That(File.ReadAllText(source), Is.EqualTo(original));
            Assert.That(File.ReadAllText(owner), Is.EqualTo(call));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public async Task StrictCheck_AFailedRestorePointsToAPreBuildAlternative()
    {
        var path = Path.Combine(_specs, "obj", "project.nuget.cache");
        var original = File.ReadAllBytes(path);
        try
        {
            File.WriteAllText(path, """{"success":false}""");

            var error = await Run(true, false, Method, "--apply", 1);

            Assert.That(error, Does.Contain("--reference Library.dll").And.Contain("edit --help project-references"));
            AssertUnchanged();
        }
        finally
        {
            File.WriteAllBytes(path, original);
        }
    }

    [TestCase("package version")]
    [TestCase("conditioned import")]
    [TestCase("invalid import")]
    [TestCase("condition")]
    [TestCase("alias")]
    [TestCase("bad project")]
    [TestCase("other cache")]
    [TestCase("traversal")]
    [TestCase("wrong hash")]
    [TestCase("wrong sibling")]
    [TestCase("bad snapshot")]
    [TestCase("bad assets")]
    [TestCase("unknown assets format")]
    public async Task StrictCheck_RejectsUnverifiedOrStaleInputs(string issue)
    {
        var data = JsonNode.Parse(_restored) ?? throw new InvalidOperationException();
        var restore = data["project"]?["restore"] ?? throw new InvalidOperationException();
        var packages = data["libraries"] ?? throw new InvalidOperationException();
        switch (issue)
        {
            case "package version":
                File.WriteAllText(_project, Project.Replace("4.3.2", "4.3.1"));
                break;
            case "conditioned import":
                File.WriteAllText(_project, Project.Replace("</ItemGroup>", """<Using Include="NUnit.Framework" Condition="false" /></ItemGroup>"""));
                break;
            case "invalid import":
                File.WriteAllText(_project, Project.Replace("</ItemGroup>", """<Using Include="System; class Extra {}" /></ItemGroup>"""));
                break;
            case "condition":
                File.WriteAllText(_project, Project.Replace("<ItemGroup>", "<ItemGroup Condition=\"false\">"));
                break;
            case "alias":
                File.WriteAllText(_project, Project.Replace("Include=\"NUnit\"", "Include=\"NUnit\" Aliases=\"n\""));
                break;
            case "unknown assets format":
                data["version"] = 5;
                break;
            case "bad project":
                restore["projectPath"] = Path.Combine(_root, "Other.csproj");
                break;
            case "other cache":
                restore["packagesPath"] = _root;
                break;
            case "traversal":
                packages["NUnit/4.3.2"]?["path"] = "nunit/../nunit/4.3.2";
                break;
            case "wrong hash":
                packages["NUnit/4.3.2"]?["sha512"] = new string('A', 88);
                break;
            case "wrong sibling":
                packages["Contracts/1.0.0"]?["path"] = "../Other/Contracts.csproj";
                break;
            case "bad snapshot":
                File.WriteAllText(_snapshot, "{");
                break;
        }

        File.WriteAllText(_assets, issue == "bad assets" ? "{" : data.ToJsonString());

        var error = await Run(true, false, Method, "--apply", 1);

        Assert.That(error, Does.Not.Contain("Verified").And.Not.Contain("CS0246"));
        AssertUnchanged();
    }

    [TestCase("", "")]
    [TestCase("Pending.cs", "CS0117")]
    [TestCase("Invoice.cs", "CS0117")]
    [TestCase("Rule128.cs", "CS0103")]
    public async Task Batch_ChecksTheEntireRevisedLibraryAndItsCallers(string brokenFile, string diagnostic)
    {
        var rules = Directory.CreateDirectory(Path.Combine(_root, "Contracts", "Rules"));
        try
        {
            var originals = new Dictionary<string, string>();
            for (var index = 1; index <= 128; index++)
            {
                var path = $"Contracts/Rules/Rule{index}.cs";
                var source = $"public static class Rule{index} {{ public static int Value() => {index}; }}";
                originals.Add(path, source);
                File.WriteAllText(Path.Combine(_root, path), source);
            }

            // Each project also contains a file outside the edit
            var pendingPath = Path.Combine(_specs, "Pending.cs");
            var pending = brokenFile == "Pending.cs" ? Pending.Replace("= 1", "= Rule128.Value()") : Pending;
            var invoice = brokenFile == "Invoice.cs" ? Contract.Replace("Post(int count) { }", "Post(int count) { Rule128.Value(); }") : Contract;
            File.WriteAllText(pendingPath, pending);
            File.WriteAllText(_contract, invoice);

            const string call = "Post(Rule1.Score() + Rule128.Score())";
            var edits = new List<string>
            {
                "--summary", "edit", "Specs/Specs.cs", "--replace", "Post()", call,
                "--next",
            };
            edits.AddRange(originals.Keys);
            edits.AddRange(["--replace", "int Value(", "int Score("]);
            if (brokenFile == "Rule128.cs")
            {
                edits.AddRange(["--next", "Contracts/Rules/Rule128.cs", "--replace", "=> 128", "=> missing"]);
            }

            var success = brokenFile.Length == 0;
            var output = await TestCli.Run(_root, [.. edits, "--apply"], success ? 0 : 1);
            if (success)
            {
                Assert.That(output, Does.Contain("Verified 129 files"));
            }
            else
            {
                Assert.That(output, Does.Contain(brokenFile).And.Contain(diagnostic).And.Not.Contain("Verified"));
            }

            var specs = success ? Broken.Replace("Post()", call) : Broken;
            Assert.That(File.ReadAllText(Path.Combine(_specs, "Specs.cs")), Is.EqualTo(specs));
            Assert.That(File.ReadAllText(pendingPath), Is.EqualTo(pending));
            Assert.That(File.ReadAllText(_contract), Is.EqualTo(invoice));
            foreach (var pair in originals)
            {
                var expected = success ? pair.Value.Replace("int Value(", "int Score(") : pair.Value;
                Assert.That(File.ReadAllText(Path.Combine(_root, pair.Key)), Is.EqualTo(expected), pair.Key);
            }
        }
        finally
        {
            rules.Delete(recursive: true);
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Batch_ChecksEveryCallerOfTheEditedContract(bool contractFirst, bool staleCall)
    {
        var billing = Directory.CreateDirectory(Path.Combine(_root, "Billing"));
        try
        {
            var project = Path.Combine(billing.FullName, "Billing.csproj");
            var source = Path.Combine(billing.FullName, "Payment.cs");
            var other = Path.Combine(billing.FullName, "Retry.cs");
            const string payment = "class Payment { void Pay() => new Invoice().Post(2); }";
            const string retry = "class Retry { void Run() => new Invoice().Post(3); }";
            File.WriteAllText(project, CallerProject);
            File.WriteAllText(source, payment);
            if (staleCall)
            {
                File.WriteAllText(other, retry);
            }

            await Restore(project);
            var contract = new List<string> { "Contracts/Invoice.cs", "--replace", "void Post(", "void Charge(" };
            var callers = new List<string>
            {
                "Specs/Specs.cs", "--replace", "Post()", "Charge(1)", "--next",
                "Billing/Payment.cs", "--replace", "Post(2)", "Charge(2)",
            };
            var first = contractFirst ? contract : callers;
            var second = contractFirst ? callers : contract;
            var result = await TestCli.Run(_root, ["--summary", "edit", .. first, "--next", .. second, "--apply"], staleCall ? 1 : 0);
            if (staleCall)
            {
                Assert.That(result, Does.Contain("CS1061").And.Contain("Retry.cs").And.Not.Contain("Verified"));
                Assert.That(File.ReadAllText(other), Is.EqualTo(retry));
                Assert.That(File.ReadAllText(source), Is.EqualTo(payment));
                Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
                AssertUnchanged();
                return;
            }

            Assert.That(result, Does.Contain("Verified 3 files"));
            Assert.That(File.ReadAllText(source), Is.EqualTo(payment.Replace("Post", "Charge")));
            Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract.Replace("Post", "Charge")));
            Assert.That(File.ReadAllText(Path.Combine(_specs, "Specs.cs")), Is.EqualTo(Broken.Replace("Post()", "Charge(1)")));
        }
        finally
        {
            billing.Delete(recursive: true);
        }
    }

    [TestCase("Send", true)]
    [TestCase("Charge", false)]
    public async Task Batch_KeepsContractsWithTheSameAssemblyNameSeparate(string method, bool valid)
    {
        var archive = Directory.CreateDirectory(Path.Combine(_root, "Archive"));
        try
        {
            var library = archive.CreateSubdirectory("Contracts");
            var client = archive.CreateSubdirectory("Client");
            var project = Path.Combine(client.FullName, "Client.csproj");
            var source = Path.Combine(client.FullName, "History.cs");
            const string history = "class History { void Save() => new Invoice().Post(3); }";
            const string oldContract = "public class Invoice { public void Post(int n) { } public void Send(int n) { } }";
            File.WriteAllText(Path.Combine(library.FullName, "Contracts.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
            File.WriteAllText(Path.Combine(library.FullName, "Invoice.cs"), oldContract);
            File.WriteAllText(project, CallerProject);
            File.WriteAllText(source, history);
            await Restore(project);

            var result = await TestCli.Run(_root,
                ["--summary", "edit", "Specs/Specs.cs", "--replace", "Post()", "Charge(1)",
                    "--next", "Contracts/Invoice.cs", "--replace", "void Post(", "void Charge(",
                    "--next", "Archive/Client/History.cs", "--replace", "Post(3)", $"{method}(3)", "--apply"], valid ? 0 : 1);

            Assert.That(File.ReadAllText(Path.Combine(library.FullName, "Invoice.cs")), Is.EqualTo(oldContract));
            if (!valid)
            {
                Assert.That(result, Does.Contain("CS1061").And.Contain("History.cs").And.Not.Contain("Verified"));
                Assert.That(File.ReadAllText(source), Is.EqualTo(history));
                Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract));
                AssertUnchanged();
                return;
            }

            Assert.That(result, Does.Contain("Verified 3 files"));
            Assert.That(File.ReadAllText(source), Is.EqualTo(history.Replace("Post", "Send")));
            Assert.That(File.ReadAllText(_contract), Is.EqualTo(Contract.Replace("Post", "Charge")));
        }
        finally
        {
            archive.Delete(recursive: true);
        }
    }

    [TestCase("Invoice.cs", "public class Invoice { public Bad Id { get; set; } }", "compiler error")]
    [TestCase("Extra.cs", "class Invalid : MissingType { }", "compiler error")]
    [TestCase("Contracts.csproj", "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>", "Could not verify restored inputs")]
    public void Batch_RechecksALibraryWhenItsCompilerInputsChange(string file, string changed, string expected)
    {
        // Arrange
        var project = Path.Combine(_root, "Contracts", "Contracts.csproj");
        var settings = File.ReadAllText(project);
        var target = Path.Combine(_root, "Contracts", file);
        var extra = Path.Combine(_root, "Contracts", "Extra.cs");
        var metadata = new EditCompilation();
        var sut = new CheckEditProjectUseCase(metadata);
        var request = new CheckEditProjectRequest
        {
            Project = new ReadEditProjectResult { Sources = [], Changes = [], Strict = true },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [project] }
        };
        var original = sut.Execute(request);
        Assert.That(original, Is.TypeOf<Result<Unit>.Success>());

        try
        {
            File.WriteAllText(target, changed);

            // Act
            var invalid = sut.Execute(request);

            // Assert
            Assert.That(invalid, Is.TypeOf<Result<Unit>.Failure>());
            Assert.That(invalid, Has
                .Property("Error")
                .Contains(expected));
        }
        finally
        {
            File.WriteAllText(project, settings);
            File.WriteAllText(_contract, Contract);
            File.Delete(extra);
        }

        var repaired = sut.Execute(request);
        Assert.That(repaired, Is.TypeOf<Result<Unit>.Success>());
    }

    private Task<string> Run(bool strict, bool fromProject, string method, string mode, int exitCode)
    {
        var directory = fromProject ? _specs : _root;
        var prefix = fromProject ? string.Empty : "Specs/";
        var args = new List<string> { "--summary", "edit" };
        if (strict)
        {
            args.Add("--project-references");
        }

        args.AddRange([prefix + "Pending.cs", "--replace", "Id = 1", "Id = 2", "--next",
            prefix + "Specs.cs", "--replace", "Post();", "Post(4);", "--add-method", method, mode]);
        return TestCli.Run(directory, args, exitCode);
    }

    private void AssertUnchanged()
    {
        Assert.That(File.ReadAllText(Path.Combine(_specs, "Specs.cs")), Is.EqualTo(Broken));
        Assert.That(File.ReadAllText(Path.Combine(_specs, "Pending.cs")), Is.EqualTo(Pending));
    }
}
