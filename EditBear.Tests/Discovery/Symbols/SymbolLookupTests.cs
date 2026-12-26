using System.Diagnostics;
using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SymbolLookupTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-symbols-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly DiscoveryCommandFactory factory = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [Test]
    public void QualifiedLookupCountsOnlyCallsToTheSelectedMethod()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store
            {
                public void Load() { }
                void Run() { Load(); }
            }

            class Other
            {
                void Load() { }
                void Run() { Load(); }
            }
            """);

        // Act
        var status = sut.Run(["callers", "Store.Load", root.FullName, "--count"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        var text = output
            .ToString()
            .Trim();

        Assert.That(text, Is.EqualTo("Store.Load bound references: 1"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void MissingWildcardCannotReuseThePreviousMemberCount()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store { public void LoadOne() { } public void LoadTwo() { } }
            """);

        // Act
        var status = sut.Run(["references", "Store.Load*", root.FullName, "--next", "Store.Missing*", "--count"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        var text = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(text, Is.EqualTo(
            "Store.Load* bound references across 2 members: 0\nStore.Missing* bound references across 0 members: 0\n"));
        Assert.That(error.ToString(), Does.StartWith("No matching declaration for Store.Missing*."));
    }

    [Test]
    public void AmbiguousOverloadKeepsOnlyEarlierTotals()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store { public void Load() { } public void Load(int key) { } }
            """);

        // Act
        var status = sut.Run(["callers", "Run", root.FullName, "--next", "Store.Load", "--next", "Next", "--count"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        var text = output
            .ToString()
            .Trim();

        Assert.That(text, Is.EqualTo("Run name candidates: 0"));
        Assert.That(error.ToString(), Does.StartWith("Ambiguous C# member 'Store.Load'"));
    }

    [TestCase("Missing.cs", "Choose an existing directory")]
    [TestCase("Store.cs", "Cannot read --reference")]
    public void ReportsTheFirstFailureBeforeSearching(string file, string expectedError)
    {
        // Arrange
        var missingReference = Path.Combine(root.FullName, "Missing.dll");
        var sut = factory.Create(null, output, error, [missingReference]);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { }");
        var path = Path.Combine(root.FullName, file);

        // Act
        var status = sut.Run(["callers", "Store.Load", path]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith(expectedError));
    }

    [Test]
    public void NameSearchReportsEarlierMatchesWhenALaterFileCannotBeDecoded()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "Z.cs"), [0x80]);

        // Act
        var status = sut.Run(["find", "Store", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("A.cs:1"));
        Assert.That(output.ToString(), Does.Not.Contain("name candidates"));
        Assert.That(error.ToString(), Does.StartWith("Search incomplete. Unsupported encoding"));
    }

    [Test]
    public async Task DefinitionResolvesTheUseSiteInTheCallingDirectory()
    {
        // Arrange
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "App.cs"), "class App { Store item; }");
        using var sut = DefinitionProcess("App.cs");

        // Act
        sut.Start();
        var stdout = sut.StandardOutput.ReadToEndAsync();
        var stderr = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        // Assert
        Assert.That(await stderr, Is.Empty);
        Assert.That(sut.ExitCode, Is.Zero);
        Assert.That((await stdout).Trim(), Is.EqualTo("Definition Store.cs:1:7  Store"));
    }

    [Test]
    public async Task DefinitionReportsMetadataWithoutInventingASourcePosition()
    {
        // Arrange
        File.WriteAllText(Path.Combine(root.FullName, "App.cs"), "class App { string item; }");
        using var sut = DefinitionProcess("App.cs");

        // Act
        sut.Start();
        var stdout = sut.StandardOutput.ReadToEndAsync();
        var stderr = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        // Assert
        Assert.That(await stderr, Is.Empty);
        Assert.That(sut.ExitCode, Is.Zero);
        Assert.That(await stdout, Is.EqualTo("Metadata string (no source location)"));
    }

    [Test]
    public async Task DefinitionFindsTheTypeInTheDirectProjectReference()
    {
        // Arrange
        CreateProjectPair();
        using var sut = DefinitionProcess("App/App.cs");
        sut.StartInfo.ArgumentList.Add("--project");
        sut.StartInfo.ArgumentList.Add("App/App.csproj");

        // Act
        sut.Start();
        var stdout = sut.StandardOutput.ReadToEndAsync();
        var stderr = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        // Assert
        Assert.That(await stderr, Is.Empty);
        Assert.That(sut.ExitCode, Is.Zero);
        Assert.That((await stdout).Trim(), Is.EqualTo($"Definition Library{Path.DirectorySeparatorChar}Store.cs:1:14  Store"));
    }

    [TestCase("find")]
    [TestCase("definitions")]
    public void ConsecutiveDefinitionsAreGroupedBySourceFile(string verb)
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var first = Path.Combine(root.FullName, "A.cs");
        var second = Path.Combine(root.FullName, "B.cs");
        File.WriteAllText(first, "partial class Store { }\npartial class Store { }");
        File.WriteAllText(second, "partial class Store { }");
        var firstPath = Path.GetRelativePath(Environment.CurrentDirectory, first);
        var secondPath = Path.GetRelativePath(Environment.CurrentDirectory, second);
        var expected = $"Definition\n {firstPath}:1,2\n {secondPath}:1\nStore name candidates: 3\n";

        // Act
        var status = sut.Run([verb, "Store", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        var text = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(text, Is.EqualTo(expected));
    }

    [Test]
    public void BatchCountsRespectCasePerLanguageAndEscapedSelectors()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }");
        File.WriteAllText(Path.Combine(root.FullName, "B.vb"), "Class STORE\nEnd Class");

        // Act
        var status = sut.Run(["find", "Store", root.FullName, "--next", "store", "--next", "@Store", "--count"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        var text = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(text, Is.EqualTo(
            "Store name candidates: 2\nstore name candidates: 1\n@Store name candidates: 2\n"));
    }

    [Test]
    public void RepeatedSelectorsKeepTheirPositionInTheOutput()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { }");

        // Act
        var status = sut.Run(["find", "Store", root.FullName, "--next", "Missing", "--next", "Store", "--count"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        var text = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(text, Is.EqualTo(
            "Store name candidates: 1\nMissing name candidates: 0\nStore name candidates: 1\n"));
    }

    [TestCase("<TargetFramework>net9.0</TargetFramework>", "Expected plain net10.0")]
    [TestCase("<TargetFramework>net10.0</TargetFramework><LangVersion>latest</LangVersion>", "Expected plain net10.0")]
    [TestCase("<TargetFramework>net10.0</TargetFramework>", "Expected one unconditional ProjectReference.")]
    public async Task DefinitionRejectsUnsupportedProjectSettingsBeforeCompilation(
        string properties,
        string expectedError)
    {
        // Arrange
        File.WriteAllText(Path.Combine(root.FullName, "App.cs"), "class App { Store item; }");
        var project = $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>{properties}</PropertyGroup></Project>";
        File.WriteAllText(Path.Combine(root.FullName, "App.csproj"), project);
        using var sut = DefinitionProcess("App.cs");
        sut.StartInfo.ArgumentList.Add("--project");
        sut.StartInfo.ArgumentList.Add("App.csproj");

        // Act
        sut.Start();
        var stdout = sut.StandardOutput.ReadToEndAsync();
        var stderr = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        // Assert
        Assert.That(sut.ExitCode, Is.EqualTo(1));
        Assert.That(await stdout, Is.Empty);
        Assert.That(await stderr, Does.StartWith(expectedError));
    }

    [TestCase("Outside.cs", "File must be in the calling project.")]
    [TestCase("App/App.cs", "Library cannot have further references.")]
    public async Task DefinitionChecksCallerMembershipBeforeTheLibrary(string source, string expectedError)
    {
        // Arrange
        CreateProjectPair("""<ItemGroup><ProjectReference Include="../Other.csproj" /></ItemGroup>""");
        File.WriteAllText(Path.Combine(root.FullName, "Outside.cs"), "class App { Store item; }");
        using var sut = DefinitionProcess(source);
        sut.StartInfo.ArgumentList.Add("--project");
        sut.StartInfo.ArgumentList.Add("App/App.csproj");

        // Act
        sut.Start();
        var stdout = sut.StandardOutput.ReadToEndAsync();
        var stderr = sut.StandardError.ReadToEndAsync();
        await sut.WaitForExitAsync();

        // Assert
        Assert.That(sut.ExitCode, Is.EqualTo(1));
        Assert.That(await stdout, Is.Empty);
        Assert.That(await stderr, Does.StartWith(expectedError));
    }

    private void CreateProjectPair(string libraryItems = "")
    {
        var app = root.CreateSubdirectory("App");
        var library = root.CreateSubdirectory("Library");
        File.WriteAllText(Path.Combine(app.FullName, "App.cs"), "class App { Store item; }");
        File.WriteAllText(Path.Combine(library.FullName, "Store.cs"), "public class Store { }");
        File.WriteAllText(Path.Combine(app.FullName, "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><ProjectReference Include="../Library/Library.csproj" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(library.FullName, "Library.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              {libraryItems}
            </Project>
            """);
    }

    private Process DefinitionProcess(string file)
    {
        var cli = Path.Combine(AppContext.BaseDirectory, "EditBear.dll");
        var process = new Process();
        process.StartInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root.FullName,
            ArgumentList = { cli, "definition", file, "1", "13" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        return process;
    }
}
