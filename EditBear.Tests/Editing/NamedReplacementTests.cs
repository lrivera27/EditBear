using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class NamedReplacementTests
{
    private const string Original = "class A { int First() => 25; int Other() => 25; int Last() => 25 + 25; }";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-scoped-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly EditingFactory factory = new();
    private string Source => Path.Combine(folder.FullName, "A.cs");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void IndependentMethodsRetainCountsInReverseRequestOrder()
    {
        // Arrange
        File.WriteAllText(Source, Original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "Last", "--replace=2", "25", "200",
            "--in", "A.First()", "--replace", "25", "1", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class A { int First() => 1; int Other() => 25; int Last() => 200 + 200; }"));
        Assert.That(output.ToString(), Does.Contain("made 3 replacements. Verified 1 file"));
    }

    [TestCase("First")]
    [TestCase(@"F\irst")]
    public void RepeatedSelectorsSeeThePrecedingReplacement(string first)
    {
        // Arrange
        File.WriteAllText(Source, Original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", first, "--replace", "25", "32",
            "--in", "A.First()", "--replace", "32", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class A { int First() => 100; int Other() => 25; int Last() => 25 + 25; }"));
        Assert.That(output.ToString(), Does.Contain("made 2 replacements."));
    }

    [Test]
    public void ARepeatedTargetReadsTheChangesFromEarlierIndependentMethods()
    {
        // Arrange
        File.WriteAllText(Source, Original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "First", "--replace", "25", "32",
            "--in", "Other", "--replace", "25", "50", "--in", "A.First()", "--replace", "32", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class A { int First() => 100; int Other() => 50; int Last() => 25 + 25; }"));
        Assert.That(output.ToString(), Does.Contain("made 3 replacements."));
    }

    [TestCase("Missing", "100", "Change 3 Could not find method")]
    [TestCase("First", "100", "Change 3 found no exact match")]
    [TestCase("Other", "(", "Change 3 syntax error")]
    public void FailingAfterIndependentMethodsKeepsTheOriginalFile(
        string method,
        string replacement,
        string message)
    {
        // Arrange
        File.WriteAllText(Source, Original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "First", "--replace", "25", "32",
            "--in", "Last", "--replace=2", "25", "1", "--in", method, "--replace", "25", replacement, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(message));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public void LaterEditsUseTheLineEndingLeftByAnEarlierMultilineStringChange()
    {
        // Arrange
        File.WriteAllText(Source, "class A { string First() => @\"a\r\nb\";\n string Last() => @\"x\"; }");
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "First", "--replace", "@\"a\nb\"", "@\"z\"",
            "--in", "Last", "--replace", "@\"x\"", "@\"x\ny\"", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class A { string First() => @\"z\";\n string Last() => @\"x\ny\"; }"));
    }

    [TestCase("100", "Last", "Change 2 matched more than once")]
    [TestCase("(", "Missing", "Change 1 syntax error")]
    [TestCase("100", "Missing", "Change 2 Could not find method")]
    public void ReportsTheFirstInvalidChangeWithoutWriting(string first, string second, string reason)
    {
        // Arrange
        File.WriteAllText(Source, Original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "First", "--replace", "25", first,
            "--in", second, "--replace", "25", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(reason));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public void VisualBasicMethodsKeepCaseInsensitiveNamesAndLiteralBoundaries()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.vb");
        File.WriteAllText(path, "Class A\n Function One() As Integer\n Return 25 ' 25\n End Function\n"
            + " Function Two() As Integer\n Return 125 + 25\n End Function\nEnd Class");
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "two", "--replace", "25", "100",
            "--in", "A.ONE()", "--replace", "25", "10", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(path), Is.EqualTo("Class A\n Function One() As Integer\n Return 10 ' 25\n End Function\n Function Two() As Integer\n Return 125 + 100\n End Function\nEnd Class"));
    }
}
