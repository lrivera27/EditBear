using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SharedDependencyTests
{
    private const string Source = """
        namespace App;
        public class Reader() { }
        public class Writer() { }
        public class Factory
        {
            public Writer Create()
            {
                var reader = new Reader();
                return new Writer();
            }
        }
        """;
    private const string Tests = """
        namespace App;
        class TestAttribute : System.Attribute { }
        static class Cli
        {
            public static string CliPath => "tool.dll";
            public static void Run(string command) { }
        }
        class Checks
        {
            [Test] public void Both()
            {
                Cli.Run("read");
                Cli.Run("write");
            }
        }
        """;
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string SourcePath => Path.Combine(folder.FullName, "Source.cs");
    private string DependencyPath => Path.Combine(folder.FullName, "Config.cs");
    private string FixturePath => Path.Combine(folder.FullName, "ConfigTests.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(SourcePath, Source);
        File.WriteAllText(Path.Combine(folder.FullName, "Checks.cs"), Tests);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void PreviewReportsShiftedFactoryLocationsAndLeavesAllFilesUntouched()
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["add-dependency", "Reader", "Writer", "--shared", "Config", "--create",
            "--context", "--test-usage", "read", "write", "--fixture", "ConfigTests", "APP_KEY",
            "--root", folder.FullName, "--preview"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Factory blocks: 1"));
        Assert.That(output.ToString(), Does.Contain("Source.cs:9  var reader = new Reader(config);"));
        Assert.That(output.ToString(), Does.Contain("Source.cs:10  return new Writer(config);"));
        Assert.That(output.ToString(), Does.Contain("Planned constructors: 2, call sites: 2"));
        Assert.That(output.ToString(), Does.Contain("public class ConfigTests"));
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(Source));
        Assert.That(File.Exists(DependencyPath), Is.False);
        Assert.That(File.Exists(FixturePath), Is.False);
    }

    [Test]
    public void ContextShowsTheOriginalCallerOnceBetweenTheFactoryAndCount()
    {
        // Arrange
        var sut = CreateCommandWithCaller();

        // Act
        var exit = sut.Run(["add-dependency", "Reader", "Writer", "--shared", "Config", "--create",
            "--context", "--root", folder.FullName, "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Match(
            @"Source\.cs:10  return new Writer\(config\);\r?\nSelected caller lines Display\.cs\r?\nreturn reader\.Read\(\);\r?\nPlanned constructors: 2, call sites: 2"));
        Assert.That(output
            .ToString()
            .Split("return reader.Read();"), Has.Length.EqualTo(2));
    }

    [Test]
    public void PreviewWithoutContextOmitsTheOriginalCaller()
    {
        // Arrange
        var sut = CreateCommandWithCaller();

        // Act
        var exit = sut.Run(["add-dependency", "Reader", "Writer", "--shared", "Config", "--create",
            "--root", folder.FullName, "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.StartWith("Planned constructors: 2, call sites: 2"));
        Assert.That(output.ToString(), Does.Not.Contain("Display.cs").And.Not.Contain("return reader.Read();"));
    }

    private RefactoringCommand CreateCommandWithCaller()
    {
        var reader = Source.Replace("class Reader() { }", "class Reader() { public int Read() => 9; }");
        var caller = "namespace App; public class Display { public int Value(Reader reader) { return reader.Read(); } }";
        File.WriteAllText(SourcePath, reader);
        File.WriteAllText(Path.Combine(folder.FullName, "Display.cs"), caller);

        return CreateCommand();
    }

    [TestCase("missing", "ConfigTests", "All inputs must resolve to one helper.")]
    [TestCase("write", "Config", "Destination already exists:")]
    public void FailedFixtureLeavesTheSharedDependencyUnwritten(string secondInput, string fixture, string reason)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["inject", "Reader", "Writer", "--shared", "Config", "--create",
            "--context", "--test-usage", "read", secondInput, "--fixture", fixture, "APP_KEY",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(reason));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(Source));
        Assert.That(File.Exists(DependencyPath), Is.False);
        Assert.That(File.Exists(FixturePath), Is.False);
    }

    [Test]
    public void MissingExampleInAnEarlierStepDoesNotInvalidateTheCurrentFixture()
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["refactor", "inject", "Reader", "--shared", "Config", "--create",
            "--context", "--test-usage", "missing", "--then", "inject", "Writer", "--shared", "Other", "--create",
            "--context", "--test-usage", "write", "--fixture", "ConfigTests", "APP_KEY",
            "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("No test invocation found for missing"));
        Assert.That(File.ReadAllText(FixturePath), Does.Contain("start.Environment[\"APP_KEY\"] = value;"));
        Assert.That(File.ReadAllText(SourcePath), Does.Contain("return new Writer(other);"));
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], true, writer);
    }
}
