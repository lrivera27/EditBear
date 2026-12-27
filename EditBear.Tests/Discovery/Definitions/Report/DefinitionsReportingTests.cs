using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions.Report;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DefinitionsReportingTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-definitions-report-");
    private readonly DiscoveryCommandFactory factory = new();

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void CompletedScanReportsTotalsInRequestOrder()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store { void Load() {} }");

        // Act
        var status = sut.Run(["definitions", "Store", root.FullName, "--next", "Missing", "--count"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Is.EqualTo("Store name candidates: 1\nMissing name candidates: 0\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void IncompleteBatchWritesOnlyTheFirstSelectorsLocationsOnce()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var sut = factory.Create(null, output, error);
        var source = Path.Combine(root.FullName, "A.cs");
        var unreadable = Path.Combine(root.FullName, "B.cs");
        File.WriteAllText(source, "class Store {\nvoid Load() {}\n}");
        File.WriteAllBytes(unreadable, [0x80]);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, source);
        var expectedOutput = $"Definition {relative}:1\n";
        var expectedError = $"Search incomplete. Unsupported encoding in '{unreadable}'.\n";

        // Act
        var status = sut.Run(["definitions", "Store", root.FullName, "--next", "Load"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.EqualTo(expectedOutput));
        Assert.That(error.ToString(), Is.EqualTo(expectedError));
    }

    [Test]
    public void IncompleteCountDoesNotPrintATotal()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Store {}");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.cs"), [0x80]);

        // Act
        var status = sut.Run(["definitions", "Store", root.FullName, "--count"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Search incomplete."));
    }

    [Test]
    public void InvalidPathIsReportedWithoutAnIncompleteScanMessage()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var sut = factory.Create(null, output, error);
        var missing = Path.Combine(root.FullName, "Missing.cs");

        // Act
        var status = sut.Run(["definitions", "Store", missing]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith("Choose an existing directory"));
    }
}
