using System.Text;
using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SourceEncodingTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-encoding-");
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

    [TestCase("utf-8")]
    [TestCase("utf-16")]
    [TestCase("utf-16BE")]
    [TestCase("utf-32")]
    [TestCase("utf-32BE")]
    public void FocusDecodesUnicodeSourceWithPreamble(string encodingName)
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Store.cs");
        var encoding = Encoding.GetEncoding(encodingName);
        File.WriteAllText(path, "class Store { string Title() => \"Café\"; }", encoding);

        // Act
        var status = sut.Run(["focus", "Title", "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Café"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public void FocusSkipsMalformedSourceAndReportsTheFile()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Broken.cs");
        File.WriteAllBytes(path, [.. "class Store {} // "u8, 0xFF]);

        // Act
        var status = sut.Run(["focus", "Store", "--root", root.FullName]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain("Unsupported encoding").And.Contain("Broken.cs"));
    }

    [Test]
    public void FindReportsIncompleteSearchForMalformedSource()
    {
        // Arrange
        var sut = factory.Create(null, output, error);
        var path = Path.Combine(root.FullName, "Broken.cs");
        File.WriteAllBytes(path, [.. "class Store {} // "u8, 0xFF]);

        // Act
        var status = sut.Run(["find", "Store", path]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain("Unsupported encoding").And.Contain("Broken.cs"));
    }
}
