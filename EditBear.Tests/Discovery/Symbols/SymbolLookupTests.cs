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
        Assert.That(output.ToString().Trim(), Is.EqualTo("Store.Load bound references: 1"));
        Assert.That(error.ToString(), Is.Empty);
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
        var cli = Path.Combine(AppContext.BaseDirectory, "EditBear.dll");
        using var sut = new Process();
        sut.StartInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root.FullName,
            ArgumentList = { cli, "definition", "App.cs", "1", "13" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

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
}
