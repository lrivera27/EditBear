using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DependencyTestUsageTests
{
    private const string Source = "namespace App; public class Reader() { }";
    private const string TestTypes = """
        namespace App;
        class TestAttribute : System.Attribute { }
        class SetUpAttribute : System.Attribute { }
        static class Cli
        {
            public static string CliPath => "tool.dll";
            public static string Execute(string input) => input;
            public static void Run(string command) { }
        }
        static class Other
        {
            public static string CliPath => "other.dll";
            public static void Run(string command) { }
        }
        static class HiddenGetter
        {
            public static string CliPath { private get; set; } = "tool.dll";
            public static void Run(string command) { }
        }
        static class NoPath
        {
            public static void Run(string command) { }
        }
        """;
    private const string Checks = """
        namespace App;
        class Checks
        {
            [SetUp] public void Start() { }
            [Test] public void Read()
            {
                Cli.Run("read");
                Cli.Run("list");
            }
            [Test] public void Write()
            {
                Cli.Run("write");
            }
            [Test] public void Nested() => Other.Run(Cli.Execute("nested"));
            [Test] public void Later() => Other.Run("read");
            [Test] public void Alternate() => Other.Run("alternate");
            [Test] public void Instance() => Run("instance");
            [Test] public void PrivatePath() => HiddenGetter.Run("hidden");
            [Test] public void MissingPath() => NoPath.Run("no-path");
            private void Run(string input) { }
        }
        """;
    private const string OrderedExamples = "Test fixture App.Checks\n[SetUp] public void Start() { }\n"
        + "Checks.cs Write()\nCli.Run(\"write\");\nChecks.cs Read()\nCli.Run(\"read\");\nApp.Cli\nstatic class Cli";
    private const string SharedExamples = "Checks.cs Read()\nCli.Run(\"read\");\nCli.Run(\"list\");\nApp.Cli\nstatic class Cli";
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
        File.WriteAllText(Path.Combine(folder.FullName, "Cli.cs"), TestTypes.ReplaceLineEndings("\r\n"));
        File.WriteAllText(Path.Combine(folder.FullName, "Checks.cs"), Checks);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    public static IEnumerable<TestCaseData> InvalidHelpers() =>
    [
        new TestCaseData(new List<string> { "read", "alternate" }, "All inputs must resolve to one helper."),
        new TestCaseData(new List<string> { "read", "instance" }, "Choose a single static helper."),
        new TestCaseData(new List<string> { "missing", "instance" }, "Choose a single static helper."),
        new TestCaseData(new List<string> { "no-path" }, "Expected an accessible static string CliPath property."),
        new TestCaseData(new List<string> { "hidden" }, "Expected an accessible static string CliPath property.")
    ];

    [TestCaseSource(nameof(InvalidHelpers))]
    public void RejectsInputsThatCannotProvideOneFixtureHelper(List<string> inputs, string reason)
    {
        // Arrange
        var sut = CreateCommand();
        var arguments = FixtureArguments(inputs);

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

    [TestCase("write", "read", OrderedExamples)]
    [TestCase("read", "list", SharedExamples)]
    public void ReportsFirstExamplesInInputOrderWithoutRepeatingSetupOrStatements(
        string first,
        string second,
        string expected)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = ["inject", "Reader", "--shared", "Config", "--create",
            "--context", "--test-usage", first, second, "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        var report = output
            .ToString()
            .ReplaceLineEndings("\n");
        Assert.That(report, Does.Contain(expected));
        Assert.That(report.Split("[SetUp] public void Start()"), Has.Length.EqualTo(2));
        Assert.That(report.Split("Checks.cs Read()"), Has.Length.EqualTo(2));
        Assert.That(report.Split("Cli.Run(\"read\");"), Has.Length.EqualTo(2));
        Assert.That(report, Does.Not.Contain("Checks.cs Later()"));
        Assert.That(File.Exists(DependencyPath), Is.True);
        Assert.That(File.Exists(FixturePath), Is.False);
    }

    [Test]
    public void NestedTestCallsSelectTheHelperReceivingTheInput()
    {
        // Arrange
        var sut = CreateCommand();
        var arguments = FixtureArguments(["nested"]);

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(FixturePath), Does.Contain("Cli.CliPath").And.Not.Contain("Other.CliPath"));
    }

    [Test]
    public void FixtureUsesLineFeedsEvenBesideACarriageReturnLineFeedHelper()
    {
        // Arrange
        var sut = CreateCommand();
        var arguments = FixtureArguments(["read", "write"]);

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        var source = File.ReadAllText(FixturePath);
        Assert.That(source, Does.StartWith("#nullable enable\nusing System;\n"));
        Assert.That(source, Does.Not.Contain("\r"));
        Assert.That(source, Does.EndWith("        return text;\n    }\n}"));
        Assert.That(output.ToString(), Does.Contain("#nullable enable\nusing System;\n"));
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], false, writer);
    }

    private List<string> FixtureArguments(List<string> inputs)
    {
        return ["inject", "Reader", "--shared", "Config", "--create", "--context", "--test-usage",
            .. inputs, "--fixture", "ConfigTests", "APP_KEY", "--root", folder.FullName, "--apply"];
    }
}
