using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DiscoveryCommandV2Tests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-discovery-v2-");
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

    [TestCase("find", "Load name candidates: 3")]
    [TestCase("references", "Load name candidates: 2")]
    [TestCase("callers", "Load name candidates: 1")]
    public void ReportsRequestedNameMatches(string verb, string expected)
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), """
            class Store
            {
                void Load() { }
                void Run() { Load(); var name = nameof(Load); }
            }
            """);

        // Act
        var status = sut.Run([verb, "Load", root.FullName, "--count"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Is.EqualTo(expected + Environment.NewLine));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void AppliesBatchOptionsAndPreservesNameOrder()
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.vb"), "Class STORE\nEnd Class");
        File.WriteAllText(Path.Combine(root.FullName, "StoreTests.cs"), "class Store { }");

        // Act
        var status = sut.Run(["find", "Missing", root.FullName, "--next", "Store", "--exclude-tests", "--count"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString().ReplaceLineEndings("\n"), Is.EqualTo("Missing name candidates: 0\nStore name candidates: 1\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase("Expected find, references or callers.")]
    [TestCase("Expected a name after --next.", "find", "Load", "Missing.cs", "--next")]
    [TestCase("Use a bare name", "callers", "Store.Load")]
    public void InvalidArgumentsReturnTheParserErrorBeforeDiscovery(string message, params string[] arguments)
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        var input = arguments.ToList();

        // Act
        var status = sut.Run(input);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith(message));
    }

    [Test]
    public void MissingSourceReportsTheDiscoveryError()
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        var missing = Path.Combine(root.FullName, "Missing.cs");

        // Act
        var status = sut.Run(["find", "Load", missing]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(missing));
    }

    [Test]
    public void IncompleteLookupSeparatesEarlierMatchesFromTheError()
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { }");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var status = sut.Run(["find", "Store", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("A.cs:1").And.Not.Contain("name candidates"));
        Assert.That(error.ToString(), Does.StartWith("Search incomplete.").And.Contain("B.cs"));
    }

    [Test]
    public void UnexpectedOutputFailureReturnsASafeMessage()
    {
        // Arrange
        var sut = factory.CreateV2(output, error);
        output.Dispose();

        // Act
        var status = sut.Run(["find", "Store", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Is.EqualTo("Name lookup failed unexpectedly." + Environment.NewLine));
    }
}
