using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DefinitionsCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-definitions-");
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

    [TestCase("Store.cs", "class Store { void Load() { Load(); } }", "Load", 1)]
    [TestCase("Store.cs", "class Store { void Load() { Load(); } }", "load", 0)]
    [TestCase("Store.cs", "class Store { void Lo\u200Cad() {} }", "Load", 1)]
    [TestCase("Store.vb", "Class Store\nSub [Load]()\nLoad()\nEnd Sub\nEnd Class", "load", 1)]
    [TestCase("Store.vb", "Class Store\nDeclare Function Native Lib \"X\" () As Integer\nEnd Class", "Native", 1)]
    public void CountsDeclarationsWithoutUses(string file, string source, string name, int expected)
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, file);
        File.WriteAllText(path, source);

        // Act
        var status = sut.Run(["definitions", name, path, "--count"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Is.EqualTo($"{name} name candidates: {expected}{Environment.NewLine}"));
    }

    [TestCase("class Store { void @return(int item) {} }", "return")]
    [TestCase("class Store { void \\u0054arget(int item) {} }", "Target")]
    public void ShowsTheDecodedMethodNameForParameters(string source, string method)
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, source);

        // Act
        var status = sut.Run(["definitions", "item", path]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Does.Contain($"Store.cs:1 in {method}"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void PreservesSelectorOrderAndRepeatsWhenExcludingTests()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "Store.cs"), "class Store { void Load() {} void Load(int i) {} }");
        File.WriteAllText(Path.Combine(root.FullName, "StoreTests.cs"), "class StoreTests { void Load() {} }");
        var tests = root.CreateSubdirectory("Fixtures");
        File.WriteAllText(Path.Combine(tests.FullName, "App.Tests.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(tests.FullName, "Sample.cs"), "class Sample { void Load() {} }");

        // Act
        var status = sut.Run(["definitions", "Load", root.FullName, "--next", "Store", "--next", "Load", "--count", "--exclude-tests"]);

        // Assert
        Assert.That(status, Is.Zero);
        var lines = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(lines, Is.EqualTo(
            "Load name candidates: 2\nStore name candidates: 1\nLoad name candidates: 2\n"));
    }

    [Test]
    public void ReportsEarlierMatchesWithoutTotalsWhenNextFileIsUnreadable()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "A.cs"), "class Widget {}");
        File.WriteAllBytes(Path.Combine(root.FullName, "B.vb"), [0xff, 0x80]);
        File.WriteAllText(Path.Combine(root.FullName, "C.cs"), "class Widget {}");

        // Act
        var status = sut.Run(["definitions", "Widget", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("A.cs:1").And.Not.Contain("C.cs").And.Not.Contain("name candidates"));
        Assert.That(error.ToString(), Does.Contain("Unsupported encoding").And.Contain("B.vb"));
    }
}
