using System.Diagnostics;
using System.Text.Json.Nodes;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing;

[NonParallelizable]
public class RestoredProjectGraphTests
{
    private const string ProjectStart = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
          </PropertyGroup>
        """;
    private const string CoreReference = """<ProjectReference Include="../Core/Core.csproj" />""";
    private const string FormsProject = ProjectStart + """
          <ItemGroup>
            <PackageReference Include="NUnit" Version="4.3.2" PrivateAssets="all" />
            <Using Include="NUnit.Framework" />
            <ProjectReference Include="../Core/Core.csproj" />
          </ItemGroup>
        </Project>
        """;
    private const string SpecsProject = ProjectStart + """
          <ItemGroup>
            <ProjectReference Include="../Forms/Forms.csproj" />
            <ProjectReference Include="../Tools/Tools.csproj" />
          </ItemGroup>
        </Project>
        """;
    private const string Core = "public static class Rule { public static int Read(List<int> values) => values.Count; }";
    private const string Form = "public class Form { public void Check() => Assert.That(Rule.Read([]), Is.Zero); }";
    private const string Tool = "public class Tool { public int Count() => Rule.Read([]); }";
    private const string Spec = "class Spec { int Check() => Rule.Read([]) + new Tool().Count(); }";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private string CoreSource => Path.Combine(root.FullName, "Core", "Rule.cs");
    private string FormSource => Path.Combine(root.FullName, "Forms", "Form.cs");
    private string ToolSource => Path.Combine(root.FullName, "Tools", "Tool.cs");
    private string SpecSource => Path.Combine(root.FullName, "Specs", "Spec.cs");
    private string FormsPath => Path.Combine(root.FullName, "Forms", "Forms.csproj");
    private string SpecsPath => Path.Combine(root.FullName, "Specs", "Specs.csproj");
    private string FormsAssets => Path.Combine(root.FullName, "Forms", "obj", "project.assets.json");
    private string OriginalAssets => Path.Combine(root.FullName, "Forms.assets.json");
    private string SpecAssets => Path.Combine(root.FullName, "Specs", "obj", "project.assets.json");
    private string OriginalSpecAssets => Path.Combine(root.FullName, "Specs.assets.json");

    [OneTimeSetUp]
    public async Task RestoreProjects()
    {
        root.CreateSubdirectory(".git");
        var core = root.CreateSubdirectory("Core");
        root.CreateSubdirectory("Forms");
        var tools = root.CreateSubdirectory("Tools");
        root.CreateSubdirectory("Specs");
        var empty = root.CreateSubdirectory("empty");
        File.WriteAllText(Path.Combine(core.FullName, "Core.csproj"), ProjectStart + "</Project>");
        File.WriteAllText(FormsPath, FormsProject);
        File.WriteAllText(Path.Combine(tools.FullName, "Tools.csproj"), ProjectStart + $"<ItemGroup>{CoreReference}</ItemGroup></Project>");
        File.WriteAllText(SpecsPath, SpecsProject);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root.FullName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "restore", SpecsPath, "-m:1", "--source", empty.FullName, "-p:NuGetAudit=false" }
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
        File.Copy(FormsAssets, OriginalAssets);
        File.Copy(SpecAssets, OriginalSpecAssets);
    }

    [SetUp]
    public void SetUp()
    {
        File.Copy(OriginalAssets, FormsAssets, overwrite: true);
        File.Copy(OriginalSpecAssets, SpecAssets, overwrite: true);
        File.WriteAllText(FormsPath, FormsProject);
        File.WriteAllText(SpecsPath, SpecsProject);
        File.WriteAllText(CoreSource, Core);
        File.WriteAllText(FormSource, Form);
        File.WriteAllText(ToolSource, Tool);
        File.WriteAllText(SpecSource, Spec);
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public async Task StrictPreviewResolvesTransitiveProjectsAndPrivatePackagesWithoutBuildOutputs()
    {
        // Arrange
        var arguments = new List<string> { "edit", "--project-references", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--preview" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Would change"));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
        Assert.That(root.EnumerateFiles("*.dll", SearchOption.AllDirectories), Is.Empty);
    }

    [TestCase("Specs/Spec.cs", "Core/Rule.cs")]
    [TestCase("Core/Rule.cs", "Specs/Spec.cs")]
    public async Task ChecksTheEntireProposalRegardlessOfProjectOrder(string first, string last)
    {
        // Arrange
        var arguments = new List<string>
        {
            "--summary", "edit", first, "Forms/Form.cs", "Tools/Tool.cs", last, "--replace", "Read(", "Measure(", "--apply"
        };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Verified 4 files"));
        Assert.That(File.ReadAllText(CoreSource), Does.Contain("int Measure(List<int> values)"));
        Assert.That(File.ReadAllText(FormSource), Does.Contain("Assert.That(Rule.Measure([]), Is.Zero)"));
        Assert.That(File.ReadAllText(ToolSource), Does.Contain("int Count() => Rule.Measure([])"));
        Assert.That(File.ReadAllText(SpecSource), Does.Contain("Rule.Measure([]) + new Tool().Count()"));
        Assert.That(root.EnumerateFiles("*.dll", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public async Task RejectsAnUnchangedIntermediateCallerBeforeWritingTheBatch()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Core/Rule.cs", "Specs/Spec.cs", "Forms/Form.cs", "--replace", "Read(", "Measure(", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Tool.cs").And.Contain("CS0117").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(FormSource), Is.EqualTo(Form));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsAStaleUseInTheRootAgainstTheOriginalTransitiveContract()
    {
        // Arrange
        var arguments = new List<string>
        {
            "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--next",
            "Core/Rule.cs", "Forms/Form.cs", "Tools/Tool.cs", "--replace", "Read(", "Measure(", "--apply"
        };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Spec.cs").And.Contain("CS0117").And.Contain("No files written."));
        Assert.That(File.ReadAllText(CoreSource), Is.EqualTo(Core));
        Assert.That(File.ReadAllText(ToolSource), Is.EqualTo(Tool));
        Assert.That(File.ReadAllText(FormSource), Is.EqualTo(Form));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task DoesNotExposeAPrivatePackageToTheCaller()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "int Check()", "[NUnit.Framework.Test] int Check()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Spec.cs").And.Contain("CS0246").And.Contain("NUnit"));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public void RechecksAnIndirectChangeEvenWhenItsTimestampAndLengthArePreserved()
    {
        // Arrange
        var metadata = new EditCompilation();
        var readProject = new ReadEditProjectUseCase();
        var readSnapshot = new ReadSnapshotReferencesUseCase();
        var readRestored = new ReadRestoredReferencesUseCase([]);
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var check = new CheckEditProjectUseCase();
        var sut = new CheckEditProjectOrchestrator(readProject, readSnapshot, readRestored, loadGraph, check);
        var request = new EditProject
        {
            Directory = root.CreateSubdirectory("Specs"),
            Changes = [],
            References = new ReadRestoredReferencesRequest { Project = SpecsPath, Required = true }
        };
        var first = sut.Orchestrate(request);
        Assert.That(first, Is.TypeOf<Result<Unit>.Success>());
        var timestamp = File.GetLastWriteTimeUtc(CoreSource);
        File.WriteAllText(CoreSource, Core.Replace("Read", "Size"));
        File.SetLastWriteTimeUtc(CoreSource, timestamp);

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("Form.cs").And.Contain("CS0117"));
    }

    [Test]
    public async Task RejectsAnUnverifiedPackageInADependency()
    {
        // Arrange
        var assets = JsonNode.Parse(File.ReadAllText(FormsAssets)) ?? throw new InvalidOperationException();
        assets["libraries"]?["NUnit/4.3.2"]?["sha512"] = "wrong";
        File.WriteAllText(FormsAssets, assets.ToJsonString());
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Forms.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [TestCase("""<ProjectReference Include="../Core/Core.csproj" ReferenceOutputAssembly="false" />""")]
    [TestCase("""<ProjectReference Include="../Core/Core.csproj"><Aliases>local</Aliases></ProjectReference>""")]
    [TestCase("""<ProjectReference Include="../Core/Core.csproj" Condition="false" />""")]
    [TestCase("")]
    public async Task RejectsUnsupportedOrRemovedEdgesBeforeReadingTheDependencySources(string reference)
    {
        // Arrange
        var changed = FormsProject.Replace(CoreReference, reference);
        File.WriteAllText(FormsPath, changed);
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Forms.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsMissingAssetsForAProjectWithDependencies()
    {
        // Arrange
        File.Delete(FormsAssets);
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Forms.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsAProjectCycleBeforeCompilingOrWriting()
    {
        // Arrange
        var changed = FormsProject.Replace(CoreReference, """<ProjectReference Include="Forms.csproj" />""");
        File.WriteAllText(FormsPath, changed);
        var assets = JsonNode.Parse(File.ReadAllText(FormsAssets)) ?? throw new InvalidOperationException();
        assets["project"]?["restore"]?["frameworks"]?["net10.0"]?["projectReferences"] = new JsonObject
        {
            [FormsPath] = new JsonObject { ["projectPath"] = FormsPath }
        };
        assets["libraries"]?["Core/1.0.0"]?["path"] = "Forms.csproj";
        assets["libraries"]?["Core/1.0.0"]?["msbuildProject"] = "Forms.csproj";
        File.WriteAllText(FormsAssets, assets.ToJsonString());
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Circular project reference").And.Contain("Forms.csproj").And.Contain("No files written."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsAPackageRemovedAfterRestore()
    {
        // Arrange
        var changed = FormsProject.Replace("""<PackageReference Include="NUnit" Version="4.3.2" PrivateAssets="all" />""", "");
        File.WriteAllText(FormsPath, changed);
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Forms.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task ChecksAConditionalPublicApiInATransitiveProject()
    {
        // Arrange
        File.WriteAllText(CoreSource, "#if DEBUG\npublic static class Rule { }\n#else\n" + Core + "\n#endif");
        var arguments = new List<string> { "edit", "--project-references", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("with DEBUG defined").And.Contain("Form.cs").And.Contain("CS0117"));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task AcceptsAConditionalImplementationWithAStableApi()
    {
        // Arrange
        File.WriteAllText(CoreSource, "#if DEBUG\n" + Core + "\n#else\npublic static class Rule { public static int Read(List<int> values) => 0; }\n#endif");
        var arguments = new List<string> { "edit", "--project-references", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--preview" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("Would change"));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsAnUnrestoredPackageVisibilityChange()
    {
        // Arrange
        var changed = FormsProject.Replace("""PrivateAssets="all" """, "");
        File.WriteAllText(FormsPath, changed);
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Forms.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [Test]
    public async Task RejectsACallerWhoseRestoreStillExposesAPrivatePackage()
    {
        // Arrange
        var assets = JsonNode.Parse(File.ReadAllText(SpecAssets)) ?? throw new InvalidOperationException();
        assets["targets"]?["net10.0"]?["Forms/1.0.0"]?["dependencies"]?["NUnit"] = "4.3.2";
        File.WriteAllText(SpecAssets, assets.ToJsonString());
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Specs.csproj").And.Contain("Could not verify restored inputs."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }

    [TestCase("""PrivateAssets="compile" />""")]
    [TestCase("""privateassets="all" />""")]
    [TestCase("""ExcludeAssets="compile" />""")]
    [TestCase("><excludeassets>compile</excludeassets></PackageReference>")]
    [TestCase("><PrivateAssets>compile</PrivateAssets></PackageReference>")]
    [TestCase("><IncludeAssets>runtime;build</IncludeAssets></PackageReference>")]
    public async Task RejectsUnverifiedCompileAssetFilters(string filter)
    {
        // Arrange
        var changed = FormsProject.Replace("""PrivateAssets="all" />""", filter);
        File.WriteAllText(FormsPath, changed);
        var assets = JsonNode.Parse(File.ReadAllText(FormsAssets)) ?? throw new InvalidOperationException();
        var package = assets["project"]?["frameworks"]?["net10.0"]?["dependencies"]?["NUnit"]?.AsObject() ?? throw new InvalidOperationException();
        Assert.That(package.Remove("suppressParent"), Is.True);
        File.WriteAllText(FormsAssets, assets.ToJsonString());
        var arguments = new List<string> { "edit", "Forms/Form.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Could not verify restored inputs.").And.Contain("No files written."));
        Assert.That(File.ReadAllText(FormSource), Is.EqualTo(Form));
    }

    [Test]
    public async Task RejectsTransitiveProjectVisibilityThatCannotBeInferredFromRestore()
    {
        // Arrange
        var changed = SpecsProject.Replace("</PropertyGroup>", "<DisableTransitiveProjectReferences>true</DisableTransitiveProjectReferences></PropertyGroup>");
        File.WriteAllText(SpecsPath, changed);
        var arguments = new List<string> { "edit", "Specs/Spec.cs", "--replace", "Check()", "Verify()", "--apply" };

        // Act
        var output = await TestCli.Run(root.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Could not verify restored inputs.").And.Contain("No files written."));
        Assert.That(File.ReadAllText(SpecSource), Is.EqualTo(Spec));
    }
}
