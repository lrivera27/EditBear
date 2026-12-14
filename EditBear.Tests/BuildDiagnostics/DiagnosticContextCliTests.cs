using NUnit.Framework;

namespace EditBear.Tests.BuildDiagnostics;

[TestFixture]
public class DiagnosticContextCliTests
{
    private const string Source = """
        class Calc
        {
            int Other() => 42;
            int Sum(int n)
            {
                return n + missing;
            }
            int Last() => 0;
        }
        """;

    private string _root = string.Empty;
    private string _project = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-diagnostic-").FullName;
        _project = Directory.CreateDirectory(Path.Combine(_root, "Project")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(_project, "Src")).FullName;
        _path = Path.Combine(folder, "Calc.cs");
        File.WriteAllText(_path, Source);
        File.WriteAllText(Path.Combine(_root, "External.cs"), Source);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("Src/Calc.cs")]
    [TestCase(@"Src\Calc.cs")]
    [TestCase(null)]
    public async Task Context_ReportsOneLocatedErrorAndOnlyItsMember(string? path)
    {
        var diagnostic = $"{path ?? _path}(6,20): error CS0103: unknown name";
        var log = $"noise\nA.cs(1,2): warning CS0168: ignored\nMSBUILD : error MSB1234: wrapper\n{diagnostic}\n"
            + $"Src/Calc.cs(3,9): error CS1001: later\nBuild FAILED.\n{diagnostic}\n";

        var output = await TestCli.Run(_project, ["diagnostics", "--context"], 1, log);

        Assert.That(output.TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            diagnostic, "Calc.Sum(int)", " 5 |     {", ">6 |         return n + missing;", " 7 |     }", "Build FAILED.")));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [TestCase("Legacy.vb(6,20): error BC30002: missing type")]
    [TestCase("MSBUILD : error MSB1234: failed")]
    public async Task Context_FallsBackToOneErrorAndPreservesFailure(string diagnostic)
    {
        var log = $"{diagnostic}\n{diagnostic}\nBuild succeeded.\n";

        var output = await TestCli.Run(_project, ["diagnostics", "--context"], 1, log);

        Assert.That(output.TrimEnd(), Is.EqualTo(diagnostic + Environment.NewLine + "Build FAILED."));
    }

    [Test]
    public async Task Context_CentersLongLinesOnTheDiagnostic()
    {
        var source = "class Calc { int Sum() => " + new string(' ', 400) + "missing; }";
        File.WriteAllText(_path, source);
        var column = source.IndexOf("missing", StringComparison.Ordinal) + 1;
        var log = $"Src/Calc.cs(1,{column}): error CS0103: " + new string('x', 1000);

        var output = await TestCli.Run(_project, ["diagnostics", "--context"], 1, log);

        Assert.That(output, Does.Contain("missing").And.Contain("Calc.Sum()"));
        Assert.That(output.Length, Is.LessThan(550));
    }

    [TestCase("../External.cs")]
    [TestCase("Calc.cs")]
    [TestCase("Src/Calc.cs/Invalid.cs")]
    [TestCase(@"C:\outside\Calc.cs")]
    public async Task Context_NeverSubstitutesAnUnsafeOrMissingSource(string path)
    {
        var log = $"{path}(6,20): error CS0103: unknown name";

        var output = await TestCli.Run(_project, ["diagnostics", "--context"], 1, log);

        Assert.That(output, Does.Contain("Source context unavailable").And.Not.Contain("Sum").And.Not.Contain("return"));
    }

    [Test]
    public async Task Context_RejectsLinkedAndAmbiguousEntries()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Creating Windows symbolic links may require additional privileges.");
        }

        File.CreateSymbolicLink(Path.Combine(_project, "Link.cs"), Path.Combine(_root, "External.cs"));
        Directory.CreateSymbolicLink(Path.Combine(_project, "Alias"), _root);
        File.WriteAllText(Path.Combine(_project, "Src", "calc.cs"), Source);
        foreach (var path in new List<string> { "Link.cs", "Alias/External.cs", "Src/Calc.cs" })
        {
            var log = $"{path}(6,20): error CS0103: unknown name";
            var output = await TestCli.Run(_project, ["diagnostics", "--context"], 1, log);
            Assert.That(output, Does.Contain("Source context unavailable").And.Not.Contain("return"));
        }
    }
}
