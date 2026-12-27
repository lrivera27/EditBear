using System.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.ResolveScope;

[NonParallelizable]
public class SolutionEnumRenameTests
{
    private const string Sdk = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
          </PropertyGroup>
        """;
    private const string CoreProject = Sdk + "</Project>";
    private const string LayerProject = Sdk + """
          <ItemGroup><ProjectReference Include="../Core/Core.csproj" /></ItemGroup>
        </Project>
        """;
    private const string TestProject = Sdk + """
          <ItemGroup>
            <ProjectReference Include="../Drawing/Drawing.csproj" />
            <PackageReference Include="NUnit" Version="4.3.2" />
            <Using Include="NUnit.Framework" />
            <Using Include="Canvas" />
          </ItemGroup>
        </Project>
        """;
    private const string Core = "namespace Canvas; public enum Style { Solid = 1, Soft = 2, Dashed = 3 }";
    private const string Layer = "using Ink = Canvas.Style; public class Pen { public Ink Start => Ink.Solid; }";
    private const string Tests = """
        public class PenTests : IDisposable
        {
            public void Dispose() { }
            [Test] public void Start() => Assert.That(new Pen().Start, Is.EqualTo(Style.Solid));
        }
        """;
    private const string Other = """
        namespace Patterns;
        public enum Style { Solid }
        #if DEBUG
        class Example { Style Value => Style.Solid; }
        #endif
        """;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string CoreSource => Path.Combine(root.FullName, "Core", "Style.cs");
    private string LayerSource => Path.Combine(root.FullName, "Drawing", "Pen.cs");
    private string TestSource => Path.Combine(root.FullName, "Specs", "PenTests.cs");
    private string OtherSource => Path.Combine(root.FullName, "Other", "Example.cs");
    private string SpecsPath => Path.Combine(root.FullName, "Specs", "Specs.csproj");
    private string SharedBuild => Path.Combine(root.FullName, "Specs", "Directory.Build.props");
    private string NestedProject => Path.Combine(root.FullName, "Core", "Nested", "Nested.csproj");
    private string DrawingPath => Path.Combine(root.FullName, "Drawing", "Drawing.csproj");

    [OneTimeSetUp]
    public async Task RestoreWithoutBuilding()
    {
        root.CreateSubdirectory(".git");
        var core = root.CreateSubdirectory("Core");
        core.CreateSubdirectory("Nested");
        root.CreateSubdirectory("Drawing");
        root.CreateSubdirectory("Specs");
        var other = root.CreateSubdirectory("Other");
        var feed = root.CreateSubdirectory("empty");
        File.WriteAllText(Path.Combine(core.FullName, "Core.csproj"), CoreProject);
        File.WriteAllText(DrawingPath, LayerProject);
        File.WriteAllText(SpecsPath, TestProject);
        File.WriteAllText(Path.Combine(other.FullName, "Other.csproj"), CoreProject);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root.FullName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "restore", SpecsPath, "-m:1", "--source", feed.FullName, "-p:NuGetAudit=false" }
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
    }

    [SetUp]
    public void SetUp()
    {
        File.Delete(SharedBuild);
        File.Delete(NestedProject);
        File.WriteAllText(CoreSource, Core);
        File.WriteAllText(LayerSource, Layer);
        File.WriteAllText(TestSource, Tests);
        File.WriteAllText(OtherSource, Other);
        File.WriteAllText(DrawingPath, LayerProject);
        File.WriteAllText(SpecsPath, TestProject);
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public async Task RenamesDirectAndTransitiveUsesWithoutExposingUnrelatedProjects()
    {
        // Arrange
        var arguments = new List<string> { "--summary", "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo("namespace Canvas; public enum Style { Filled = 1, Soft = 2, Dashed = 3 }"));
        Assert.That(File.ReadAllText(LayerSource), Does.Contain("Start => Ink.Filled;"));
        Assert.That(File.ReadAllText(TestSource), Does.Contain("Is.EqualTo(Style.Filled)"));
        Assert.That(File.ReadAllText(OtherSource), Is.EqualTo(Other));
        Assert.That(root.EnumerateFiles("*.dll", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public async Task PreviewFromACallerIncludesTheDeclaringProjectAndAllUses()
    {
        // Arrange
        var caller = Path.Combine(root.FullName, "Specs");
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--root", "..", "--preview" };

        // Act
        var output = await TestCli.Run(caller, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("other uses: 2").And.Contain("Style.cs").And.Contain("Pen.cs").And.Contain("PenTests.cs"));
        Assert.That(output, Does.Not.Contain("Example.cs"));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(LayerSource), Is.EqualTo(Layer));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(Tests));
    }

    [Test]
    public async Task AChainedRenameBindsAgainstTheEarlierChangeInEveryProject()
    {
        // Arrange
        var arguments = new List<string>
        {
            "refactor", "rename", "Canvas.Style.S*", "LineS*", "--expect", "2",
            "--then", "rename", "Canvas.Style.LineSolid", "Opaque", "--apply"
        };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Verified 3 written files"));
        Assert.That(File.ReadAllText(CoreSource), Does.Contain("Opaque = 1, LineSoft = 2"));
        Assert.That(File.ReadAllText(LayerSource), Does.Contain("Ink.Opaque"));
        Assert.That(File.ReadAllText(TestSource), Does.Contain("Style.Opaque"));
    }

    [Test]
    public async Task RejectsAUseThatWouldBindToAnotherConstantAfterRename()
    {
        // Arrange
        var source = "using static Canvas.Style; class Example { const int Filled = 0; int Read() => (int)Solid; }";
        File.WriteAllText(TestSource, source);
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("change binding").And.Contain("PenTests.cs").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(LayerSource), Is.EqualTo(Layer));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(source));
    }

    [Test]
    public async Task DoesNotGuessWhenTheOwnerNameIsAmbiguous()
    {
        // Arrange
        File.WriteAllText(OtherSource, "namespace Patterns; public enum Style { Solid }");
        var arguments = new List<string> { "rename", "Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Ambiguous owner"));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(Tests));
    }

    [TestCase("$(MSBuildThisFileDirectory)../Core/Core.csproj")]
    [TestCase("../Core/*.csproj")]
    [TestCase("../Core/Core.csproj;../Other/Other.csproj")]
    [TestCase("../Missing/Core.csproj")]
    public async Task AnUncertainProjectReferenceCannotHideACaller(string include)
    {
        // Arrange
        File.WriteAllText(DrawingPath, LayerProject.Replace("../Core/Core.csproj", include));
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("project references").And.Contain("Drawing.csproj"));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(LayerSource), Is.EqualTo(Layer));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(Tests));
    }

    [TestCase("""<ItemGroup><Compile Include="../Other/Example.cs" /></ItemGroup>""")]
    [TestCase("""<ItemGroup><Compile Remove="Pen.cs" /></ItemGroup>""")]
    [TestCase("<PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>")]
    public async Task CustomSourceOwnershipStopsTheWholeRename(string items)
    {
        // Arrange
        File.WriteAllText(DrawingPath, LayerProject.Replace("</Project>", items + "</Project>"));
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("source ownership").And.Contain("Drawing.csproj"));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(LayerSource), Is.EqualTo(Layer));
    }

    [TestCase("""Alias="Art" """)]
    [TestCase("""Static="true" """)]
    public async Task ImportMetadataCannotBeDroppedWhenBindingCallers(string option)
    {
        // Arrange
        var changed = TestProject.Replace("""<Using Include="Canvas" """, """<Using Include="Canvas" """ + option);
        File.WriteAllText(SpecsPath, changed);
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(Tests));
    }

    [Test]
    public async Task AllowsConditionalCodeWhenTheBoundEditsAreIdentical()
    {
        // Arrange
        File.WriteAllText(TestSource, Tests + "\n#if DEBUG\nclass TracePen { }\n#endif");
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Verified 3 written files"));
        Assert.That(File.ReadAllText(TestSource), Does.Contain("Style.Filled").And.Contain("#if DEBUG\nclass TracePen { }\n#endif"));
    }

    [Test]
    public async Task RejectsConditionalCallersWhenOnlyOneConfigurationWouldRenameThem()
    {
        // Arrange
        var source = Tests + "\n#if DEBUG\nclass TracePen { Style start = Style.Solid; }\n#endif";
        File.WriteAllText(TestSource, source);
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("conditional compilation").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(source));
    }

    [Test]
    public async Task AnInheritedReferenceCannotHideACaller()
    {
        // Arrange
        var reference = """<ProjectReference Include="../Drawing/Drawing.csproj" />""";
        File.WriteAllText(SpecsPath, TestProject.Replace(reference, ""));
        File.WriteAllText(SharedBuild, $"<Project><ItemGroup>{reference}</ItemGroup></Project>");
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Directory.Build.props").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(TestSource), Is.EqualTo(Tests));
    }

    [Test]
    public async Task NestedSourceOwnershipIsRejectedBeforePruning()
    {
        // Arrange
        File.WriteAllText(NestedProject, CoreProject);
        var arguments = new List<string> { "rename", "Canvas.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Nested projects").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
    }

    [Test]
    public async Task TheSameSymbolCanDifferBetweenProjects()
    {
        // Arrange
        var core = """
            namespace Canvas;
            public class First { public enum Style { Solid } }
            public class Second { public enum Style { Solid } }
            #if FLAG
            public class A : Second { }
            public class B : First { }
            #else
            public class A : First { }
            public class B : Second { }
            #endif
            """;
        var caller = """
            #if FLAG
            using Pick = Canvas.B;
            #else
            using Pick = Canvas.A;
            #endif
            class Pen { int Read() => (int)Pick.Style.Solid; }
            """;
        File.WriteAllText(CoreSource, core);
        File.WriteAllText(LayerSource, caller);
        File.WriteAllText(TestSource, "class PenTests { }");
        var arguments = new List<string> { "rename", "Canvas.First.Style.Solid", "Filled", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("conditional compilation").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(core));
        Assert.That(File.ReadAllText(LayerSource), Is.EqualTo(caller));
    }
}
