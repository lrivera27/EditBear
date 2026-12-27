using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Inspect;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class InspectCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-inspect-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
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

    [Test]
    public void PrintsTheOutlineBeforeAMissingMemberError()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store\n{\n    void Load() { }\n}");

        // Act
        var status = sut.Run(["inspect", path, "--outline", "Missing"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.EqualTo("1-4 class Store\n  3 void Load()\n"));
        Assert.That(error.ToString(), Does.StartWith($"{path}: Missing not found."));
    }

    [Test]
    public void ReportsOnlyTheSignaturesWhenOverloadBodiesExceedTheBudget()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Store.cs");
        var padding = new string(' ', 5000);
        File.WriteAllText(path, $"class Store\n{{\n    void Load() {{ {padding} }}\n    void Load(int value) {{ }}\n}}");

        // Act
        var status = sut.Run(["inspect", path, "--overloads", "Load"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Is.EqualTo("Showing signatures only.\nL3 Store.Load()\nL4 Store.Load(int)\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void FileWideExcerptCanInspectBrokenSource()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store {");

        // Act
        var status = sut.Run(["inspect", path, "--around", "Store"]);

        // Assert
        var actual = output
            .ToString()
            .ReplaceLineEndings("\n");
        Assert.That(status, Is.Zero);
        Assert.That(actual, Is.EqualTo("L1-1\nclass Store {\n"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void SharedSelectorRespectsEachLanguageAndRetainsFileOrder()
    {
        // Arrange
        using var output = new StringWriter();
        using var error = new StringWriter();
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var basic = Path.Combine(root.FullName, "Z.vb");
        var csharp = Path.Combine(root.FullName, "A.cs");
        File.WriteAllText(basic, "Class Store\n    Sub LOAD()\n    End Sub\nEnd Class");
        File.WriteAllText(csharp, "class Store { void Load() { } }");
        var expected = $"{basic}\nSub LOAD()\n    End Sub\n{csharp}\nvoid Load() {{ }}\n";

        // Act
        var status = sut.Run(["inspect", basic, csharp, "--in", "Load"]);

        // Assert
        var actual = output
            .ToString()
            .ReplaceLineEndings("\n");
        Assert.That(status, Is.Zero);
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }
}
