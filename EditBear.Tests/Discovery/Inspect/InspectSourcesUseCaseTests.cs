using EditBear.Discovery;
using EditBear.Discovery.Inspect;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Inspect;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class InspectSourcesUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-inspect-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ExcerptKeepsBlankLinesInSourceOrder()
    {
        // Arrange
        var sut = new InspectSourcesUseCase();
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store\n{\n\n    void Load() { }\n}");
        var request = new InspectionRequest { Path = path, Around = "Load" };
        var expected = new List<string> { "L1-5", "class Store", "{", "", "    void Load() { }", "}" };

        // Act
        var result = sut.Execute([request]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<InspectionResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Lines")
            .EqualTo(expected));
    }

    [Test]
    public void FirstFailureHasNoPartialResult()
    {
        // Arrange
        var sut = new InspectSourcesUseCase();
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store { }");
        var request = new InspectionRequest { Path = path, Around = "Missing" };

        // Act
        var result = sut.Execute([request]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<InspectionResult>.Failure>());
        Assert.That(result, Has.Property("PartialResult").Null);
        Assert.That(result, Has
            .Property("Error")
            .Contains("No exact match for --around."));
    }

    [Test]
    public void CommandRejectsAnInvalidBatchBeforeReadingTheFirstFile()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var missing = Path.Combine(root.FullName, "Missing.cs");

        // Act
        var status = sut.Run(["inspect", missing, "--next", "NotASource.txt"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("inspect File [Method]"));
    }

    [Test]
    public void CommandPrintsEarlierFilesAndMembersOnceBeforeTheFirstError()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var first = Path.Combine(root.FullName, "A.cs");
        var second = Path.Combine(root.FullName, "B.cs");
        var third = Path.Combine(root.FullName, "C.cs");
        File.WriteAllText(first, "class A { void Load() { } }");
        File.WriteAllText(second, "class B { void Save() { } }");
        var expected = $"{first}\nvoid Load() {{ }}\n{second}\nvoid Save() {{ }}\n";

        // Act
        var status = sut.Run(["inspect", first, "Load", "--next", second, "Save", "Missing", "--next", third]);

        // Assert
        var actual = output
            .ToString()
            .ReplaceLineEndings("\n");
        Assert.That(status, Is.EqualTo(1));
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(error.ToString(), Does.StartWith($"{second}: Missing not found."));
    }
}
