using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.ResolveSymbol;

[TestFixture]
public class DirectReferenceDefinitionCliTests
{
    private const string Header = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
          </PropertyGroup>
        """;
    private const string Link = """<ProjectReference Include="../Stock/Stock.csproj" />""";
    private const string Caller = Header + "<ItemGroup>" + Link + "</ItemGroup></Project>";
    private const string Library = Header + "</Project>";
    private const string Store = """
        namespace Models;
        public class Store
        {
            public int Load(int id) => id;
            public int Load(string key) => key.Length;
        }
        """;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-direct-reference-").FullName;
        Write("App/App.csproj", Caller);
        Write("App/Page.cs", "class Page { object Read(Models.Store s) =>\r\n    s.Load(1); }");
        Write("Stock/Stock.csproj", Library);
        Write("Stock/Domain/Store.cs", Store);
        Write("Stock/Other.cs", "namespace Archive; public class Store { public int Load(int id) => 2; }");
        Write("Unrelated/Store.cs", Store);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("s.Load(1)", "7", "4:16  Models.Store.Load(int)")]
    [TestCase("s.Load(\"A\")", "10", "5:16  Models.Store.Load(string)")]
    [TestCase("new Models.Store()", "16", "2:14  Models.Store")]
    public async Task ResolvesOnlyTheBoundSourceInTheDirectProject(string expression, string column, string expected)
    {
        Write("App/Page.cs", $"class Page {{ object Read(Models.Store s) =>\r\n    {expression}; }}");
        Write("App/App.csproj", Caller.Replace("../Stock/Stock.csproj", @"..\Stock\Stock.csproj"));

        var result = await Lookup(0, column);

        Assert.That(result.TrimEnd().Replace('\\', '/'), Is.EqualTo($"Definition Stock/Domain/Store.cs:{expected}"));
    }

    [TestCase("App/Page.cs", "class Page { int Read(Models.Store s) =>\n    s.Load(default); }", "CS0121")]
    [TestCase("App/Hidden.cs", "namespace Models; public class Store { public int Load(int id) => id; }", "CS0436")]
    [TestCase("Stock/Other.cs", "class Other { Missing field; }", "CS0246")]
    [TestCase("Stock/Other.cs", "#if FEATURE\nclass Other {}\n#endif", "conditional compilation")]
    [TestCase("App/Guard.cs", "#if DEBUG\nclass Guard {}\n#endif", "conditional compilation")]
    [TestCase("Directory.Build.props", "<Project/>", "inherited")]
    [TestCase("Stock/Extra.csproj", Library, "nested projects")]
    [TestCase("Stock/Stock.csproj", Caller, "further references")]
    public async Task RefusesUnverifiedScopeOrBinding(string path, string contents, string expected)
    {
        Write(path, contents);

        var error = await Lookup(1);

        Assert.That(error, Does.Contain(expected).And.Not.Contain("Definition "));
    }

    [TestCase(Link + Link)]
    [TestCase("""<ProjectReference Include="../Stock/Stock.csproj" Condition="'1'=='1'" />""")]
    [TestCase("""<ProjectReference Include="../Stock/Stock.csproj"><Aliases>Foo</Aliases></ProjectReference>""")]
    [TestCase(Link + """<Compile Remove="Page.cs" />""")]
    [TestCase(Link + """<PackageReference Include="External" />""")]
    public async Task RejectsComplexItems(string items)
    {
        Write("App/App.csproj", Caller.Replace(Link, items));

        var error = await Lookup(1);

        Assert.That(error, Does.Contain("one unconditional ProjectReference"));
    }

    [TestCase("../../Outside/Stock.csproj")]
    [TestCase("missing/../../Stock/Stock.csproj")]
    [TestCase("/outside/Stock.csproj")]
    [TestCase(@"\\server\share\Stock.csproj")]
    [TestCase("$(Root)/Stock.csproj")]
    [TestCase("../Stock/Missing.csproj")]
    public async Task RejectsNonLocalOrMissingReferences(string include)
    {
        Write("App/App.csproj", Caller.Replace("../Stock/Stock.csproj", include));

        var error = await Lookup(1);

        Assert.That(error, Does.Contain("local ProjectReference"));
    }

    [Test]
    public async Task RejectsLinkedDirectories()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Creating Windows symbolic links may require additional privileges.");
        }

        Directory.CreateSymbolicLink(Path.Combine(_root, "Linked"), Path.Combine(_root, "Stock"));
        Write("App/App.csproj", Caller.Replace("../Stock/", "../Linked/"));

        var error = await Lookup(1);

        Assert.That(error, Does.Contain("without links"));
    }

    [Test]
    public async Task KeepsAssemblyAccessChecks()
    {
        Write("Stock/Domain/Store.cs", Store.Replace("public class", "internal class"));

        var error = await Lookup(1);

        Assert.That(error, Does.Contain("CS0122"));
    }

    [Test]
    public async Task RejectsFilesOutsideTheCaller()
    {
        var error = await Lookup(1, file: "Unrelated/Store.cs");

        Assert.That(error, Does.Contain("calling project"));
    }

    private void Write(string relative, string source)
    {
        var path = Path.Combine(_root, relative);
        var directory = Path.GetDirectoryName(path) ?? _root;
        Directory.CreateDirectory(directory);
        File.WriteAllText(path, source, Encoding.UTF8);
    }

    private async Task<string> Lookup(int exitCode, string column = "7", string file = "App/Page.cs")
    {
        var before = Snapshot();
        var output = await TestCli.Run(_root, ["definition", file, "2", column, "--project", "App/App.csproj"], exitCode);

        Assert.That(Snapshot(), Is.EqualTo(before));
        return output;
    }

    private Dictionary<string, byte[]> Snapshot()
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return Directory.EnumerateFiles(_root, "*", options).ToDictionary(path => path, File.ReadAllBytes);
    }
}
