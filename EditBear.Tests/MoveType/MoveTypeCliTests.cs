using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using NUnit.Framework;

namespace EditBear.Tests.MoveType;

[TestFixture]
public class MoveTypeCliTests
{
    private string _root = string.Empty;
    private readonly List<string> _command =
    [
        "move-type", "Core/Invoice.cs", "Model/Sales/Invoice.cs", "--namespace", "Sales.Model",
        "--projects", "Core/Core.csproj", "Model/Model.csproj", "App/App.csproj", "App.Tests/App.Tests.csproj",
    ];

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-move-type-").FullName;
        Project("Core");
        Project("Model");
        Project("App", ["Core"]);
        Project("App.Tests", ["App", "Core"]);
        Write("Core/Invoice.cs", "namespace Legacy; public class Invoice { public static int Count => 1; }");
        Write("App/Client.cs", """
            using /* keep */ Legacy;
            namespace App;
            /// <summary>Reads a <see cref="Legacy.Invoice"/>.</summary>
            public class Client
            {
                // Legacy.Invoice
                public const string Label = "Legacy.Invoice";
                public Invoice Make() => new Invoice();
                public int Count => Legacy.Invoice.Count;
                public global::Legacy.Invoice Read() => new();
            }
            """);
        Write("App.Tests/Tests.cs", "using Legacy; class Tests { Invoice Read() => new App.Client().Make(); }");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task PreviewAndApply_ChangeOnlyBoundUsesAndBuildTestGraph()
    {
        Write("App/Other.cs", "namespace Other; class Invoice {} class Example { Invoice Value = new(); }");
        var before = Snapshot();
        var preview = await TestCli.Run(_root, [.. _command, "--preview"], 0);
        Assert.That(preview.Replace('\\', '/'), Does.Contain("Would change Core/Invoice.cs")
            .And.Contain("Model/Sales/Invoice.cs").And.Contain("App.Tests/App.Tests.csproj").And.Not.Contain("Other.cs"));
        AssertUnchanged(before);

        var output = await TestCli.Run(_root, ["--summary", .. _command, "--apply"], 0);
        Assert.That(output, Does.Contain("🐻 EditBear moved 1 class. Verified 6 files"));
        Assert.That(File.Exists(At("Core/Invoice.cs")), Is.False);
        Assert.That(Read("Model/Sales/Invoice.cs"), Does.StartWith("namespace Sales.Model;"));
        Assert.That(Read("App/Client.cs"), Does.StartWith("using /* keep */ Sales.Model;")
            .And.Contain("Invoice Make() => new Invoice()").And.Contain("Sales.Model.Invoice.Count")
            .And.Contain("global::Sales.Model.Invoice").And.Contain("// Legacy.Invoice").And.Contain("\"Legacy.Invoice\""));
        Assert.That(Read("App/Client.cs"), Does.Contain("cref=\"Sales.Model.Invoice\""));
        Assert.That(Read("App.Tests/Tests.cs"), Does.StartWith("using Sales.Model;"));
        Assert.That(File.ReadAllBytes(At("App/Other.cs")), Is.EqualTo(before[At("App/Other.cs")]));
        Assert.That(References("App"), Is.EqualTo(new[] { "../Model/Model.csproj" }));
        Assert.That(References("App.Tests"), Is.EquivalentTo(new[] { "../App/App.csproj", "../Model/Model.csproj" }));
        await BuildTests();
    }

    [Test]
    public async Task Apply_KeepsSharedImportsAndExistingEdgesAndMovesEncodedBlockNamespace()
    {
        Project("App", ["Core", "Model"]);
        var original = Read("App/App.csproj");
        Write("Core/Other.cs", "namespace Legacy; public class Other { public Invoice Read() => new(); }");
        Write("App/More.cs", "using Legacy; class More { Other A = new(); Invoice B = new(); }");
        const string block = "namespace Legacy\r\n{\r\n    public class Invoice { public static int Count => 1; }\r\n}\r\n";
        File.WriteAllText(At("Core/Invoice.cs"), block, Encoding.Unicode);
        await TestCli.Run(_root, [.. _command, "--apply"], 0);

        Assert.That(Read("App/App.csproj"), Is.EqualTo(original));
        Assert.That(Read("App/More.cs"), Does.Contain("using Legacy;").And.Contain("using Sales.Model;"));
        Assert.That(References("Core"), Is.EqualTo(new[] { "../Model/Model.csproj" }));
        var expected = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(block.Replace("Legacy", "Sales.Model")));
        Assert.That(File.ReadAllBytes(At("Model/Sales/Invoice.cs")), Is.EqualTo(expected));
        await BuildTests();
    }

    [Test]
    public async Task Apply_AddsDestinationDependencyAndUpdatesTypeAlias()
    {
        Write("Core/Price.cs", "namespace Legacy; public class Price {}");
        Write("Core/Invoice.cs", "namespace Legacy; public class Invoice { public Price Value = new(); public static int Count => 1; }");
        Write("App/Alias.cs", "using Bill = Legacy.Invoice; class Order { Bill Value = new(); }");
        await TestCli.Run(_root, [.. _command, "--apply"], 0);

        Assert.That(References("Model"), Is.EqualTo(new[] { "../Core/Core.csproj" }));
        Assert.That(Read("Model/Sales/Invoice.cs"), Does.Contain("using Legacy;"));
        Assert.That(Read("App/Alias.cs"), Does.Contain("using Bill = Sales.Model.Invoice;").And.Contain("Bill Value"));
        await BuildTests();
    }

    [Test]
    public async Task Apply_AddsDirectEdgeForTransitiveConsumerWithoutRemovingItsExistingEdge()
    {
        Project("App.Tests", ["App"]);
        await TestCli.Run(_root, [.. _command, "--apply"], 0);
        Assert.That(References("App.Tests"), Is.EquivalentTo(new[] { "../App/App.csproj", "../Model/Model.csproj" }));
    }

    [TestCase("partial", "partial")]
    [TestCase("comment", "comment")]
    [TestCase("custom", "unconditional")]
    [TestCase("conditionalSource", "conditional compilation")]
    [TestCase("sameProject", "separate")]
    [TestCase("duplicate", "duplicate")]
    [TestCase("internal", "public")]
    [TestCase("multiple", "alone")]
    [TestCase("collision", "already exists")]
    [TestCase("file", "already exists")]
    [TestCase("cycle", "cycle")]
    [TestCase("conditional", "unconditional")]
    [TestCase("missing", "Missing")]
    [TestCase("tests", "CS0104")]
    [TestCase("binding", "binding")]
    public async Task Apply_RejectsUnsafeMovesWithoutChangingTree(string scenario, string message)
    {
        var arguments = _command.ToList();
        switch (scenario)
        {
            case "comment":
                Write("App/Client.cs", Read("App/Client.cs").Replace("global::Legacy", "global /* preserve */ ::Legacy"));
                break;
            case "custom":
                Write("App.Tests/App.Tests.csproj", Read("App.Tests/App.Tests.csproj").Replace("</ItemGroup>", "<Compile Remove=\"Tests.cs\" /></ItemGroup>"));
                break;
            case "conditionalSource":
                Write("App.Tests/Tests.cs", "#if DEBUG\nclass Tests {}\n#endif");
                break;
            case "sameProject":
                arguments[2] = "Core/New.cs";
                break;
            case "duplicate":
                Project("App", ["Core", "Core"]);
                break;
            case "partial":
                Write("Core/Invoice.cs", Read("Core/Invoice.cs").Replace("public class", "public partial class"));
                break;
            case "internal":
                Write("Core/Invoice.cs", "namespace Legacy; internal class Invoice {}");
                Write("App/Client.cs", "");
                Write("App.Tests/Tests.cs", "");
                break;
            case "multiple":
                Write("Core/Invoice.cs", Read("Core/Invoice.cs") + " class Extra {}");
                break;
            case "collision":
                Write("Model/Other.cs", "namespace Sales.Model; public class Invoice {}");
                break;
            case "file":
                Directory.CreateDirectory(At("Model/Sales"));
                Write("Model/Sales/Invoice.cs", "// occupied");
                break;
            case "cycle":
                Write("Core/Other.cs", "namespace Legacy; public class Other { Invoice Value = new(); }");
                Write("Core/Invoice.cs", Read("Core/Invoice.cs").Replace("class Invoice", "class Invoice : Other"));
                break;
            case "conditional":
                Write("App/App.csproj", Read("App/App.csproj").Replace("Include=", "Condition='true' Include="));
                break;
            case "missing":
                Write("App/App.csproj", Read("App/App.csproj").Replace("Core.csproj", "Absent.csproj"));
                break;
            case "tests":
                Write("Model/Other.cs", "namespace Sales.Model; public class Other {}");
                Write("App.Tests/Other.cs", "namespace Local; class Other {}");
                Write("App.Tests/Tests.cs", "using Local; using Legacy; class Tests { Invoice A = new(); Other B = new(); }");
                break;
            case "binding":
                Write("Core/Invoice.cs", Read("Core/Invoice.cs").Replace("=> 1", "=> Tax.Rate"));
                Write("Core/Tax.cs", "namespace Legacy; public class Tax { public const int Rate = 1; }");
                Write("Model/Tax.cs", "namespace Sales.Model; public class Tax { public const int Rate = 2; }");
                break;
        }

        var before = Snapshot();
        var output = await TestCli.Run(_root, [.. arguments, "--apply"], 1);
        Assert.That(output, Does.Contain(message).And.Not.Contain("Changed").And.Not.Contain("Verified"));
        AssertUnchanged(before);
    }

    private void Project(string name, List<string>? dependencies = null)
    {
        Directory.CreateDirectory(At(name));
        var test = name.EndsWith(".Tests") ? "<IsTestProject>true</IsTestProject>" : string.Empty;
        var references = string.Join("", (dependencies ?? []).Select(item =>
            $"<ProjectReference Include=\"..\\{item}\\{item}.csproj\" />"));
        Write($"{name}/{name}.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework>{test}</PropertyGroup>
              <ItemGroup><!-- preserve -->{references}</ItemGroup>
            </Project>
            """);
    }

    private List<string> References(string name)
    {
        var text = Read($"{name}/{name}.csproj");
        Assert.That(text, Does.Contain("<!-- preserve -->"));
        return XElement.Parse(text).Descendants("ProjectReference").Attributes("Include")
            .Select(attribute => attribute.Value.Replace('\\', '/')).ToList();
    }

    private string At(string path) => Path.GetFullPath(Path.Combine(_root, path));
    private string Read(string path) => File.ReadAllText(At(path));
    private void Write(string path, string text) => File.WriteAllText(At(path), text);

    private Dictionary<string, byte[]> Snapshot()
    {
        return Directory.GetFiles(_root, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
    }

    private void AssertUnchanged(Dictionary<string, byte[]> before)
    {
        Assert.That(Snapshot().Keys, Is.EquivalentTo(before.Keys));
        foreach (var pair in before)
        {
            Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value));
        }

        Assert.That(Directory.Exists(At("Model/Sales")), Is.EqualTo(before.ContainsKey(Path.GetFullPath(At("Model/Sales/Invoice.cs")))));
    }

    private async Task BuildTests()
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "build", "App.Tests", "--disable-build-servers", "-p:NuGetAudit=false", "-p:RestoreSources=." },
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
    }
}
