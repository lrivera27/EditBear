using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class FocusCommandTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-focus-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [TestCase("Store.cs", "class Store {\n    int Read() => 42;\n}", "=> 42;")]
    [TestCase("Store.vb", "Class Store\n    Function Read() As Integer\n        Return 42\n    End Function\nEnd Class", "Return 42")]
    public void FindsImplementationAndTestExamples(string file, string source, string expected)
    {
        // Arrange
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        var tests = root.CreateSubdirectory("App.Tests");
        var nested = root.CreateSubdirectory("Nested");
        File.WriteAllText(Path.Combine(root.FullName, file), source);
        File.WriteAllText(Path.Combine(tests.FullName, "Orders.cs"), "class Orders { void Check() => store.Read(); }");
        File.WriteAllText(Path.Combine(nested.FullName, ".git"), "gitdir: elsewhere");
        File.WriteAllText(Path.Combine(nested.FullName, "Other.cs"), "class Unrelated { void Read() {} }");

        // Act
        var status = sut.Run(["focus", "rEAd", "Store", "READ", "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain(file + ":2").And.Contain(expected));
        Assert.That(output.ToString(), Does.Contain("store.Read()").And.Not.Contain("Unrelated"));
    }

    [TestCase("StoreTests.cs", "using Example;\nclass StoreTests { void Run() => Read(); }")]
    [TestCase("StoreTests.vb", "Imports Example\nClass StoreTests\n    Sub Run()\n        Read()\n    End Sub\nEnd Class")]
    public void DisplaysTheTestTypeAndImportsAlongsideTheExample(string file, string source)
    {
        // Arrange
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);
        File.WriteAllText(Path.Combine(root.FullName, file), source);

        // Act
        var status = sut.Run(["focus", "Read", "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Does.Contain(" [StoreTests | Example]"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void TreatsTaskTextAsSearchTermsOnly()
    {
        // Arrange
        using var task = new StringReader("Support OrderStore.SaveOrder for pending records. --root Private");
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(task, output, error);
        File.WriteAllText(Path.Combine(root.FullName, "OrderStore.cs"), "class OrderStore { void SaveOrder() { Persist(); } }");
        File.WriteAllBytes(Path.Combine(root.FullName, "Broken.cs"), [0xFF]);

        // Act
        var status = sut.Run(["focus", "--task", "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Persist();"));
        Assert.That(error.ToString(), Does.Contain("Unsupported encoding").And.Contain("Broken.cs"));
    }

    [TestCase("unknown", "No matching source")]
    [TestCase("--exclude", "Usage")]
    [TestCase("   ", "Usage")]
    [TestCase("A\nB", "Usage")]
    public void ReportsEmptyOrInvalidQueries(string term, string expected)
    {
        // Arrange
        var factory = new DiscoveryCommandFactory();
        var sut = factory.Create(null, output, error);

        // Act
        var status = sut.Run(["focus", term, "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.StartWith(expected));
    }
}
