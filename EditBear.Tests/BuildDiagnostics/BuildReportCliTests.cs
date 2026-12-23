using NUnit.Framework;

namespace EditBear.Tests.BuildDiagnostics;

[TestFixture]
public class BuildReportCliTests
{
    private const string Success = "Build succeeded.\n    0 Warning(s)\n    0 Error(s)\n";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-build-report-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("0", 0, "Build succeeded.")]
    [TestCase("7", 7, "exit 7")]
    [TestCase("-1", 1, "exit -1")]
    [TestCase("256", 1, "exit 256")]
    public async Task Build_RequiresSuccessFromTheSdkEvenWithPassingTotals(string code, int exit, string expected)
    {
        var captured = await TestCli.Run(_root, ["diagnostics", "--build", code], exit, Success);
        var streamed = await TestCli.Run(_root, ["diagnostics", "--build"], exit, Success + "dotnet build exit code " + code);
        Assert.That(streamed, Is.EqualTo(captured).And.Contain(expected));
    }

    [TestCase("Build succeeded.")]
    [TestCase("0 Error(s)")]
    [TestCase("Build FAILED.\n" + Success)]
    [TestCase("1 Error(s)\n" + Success)]
    [TestCase("error CS0103: failed\n" + Success)]
    public async Task Build_RejectsIncompleteOrContradictoryEvidence(string log)
    {
        var result = await TestCli.Run(_root, ["diagnostics", "--build", "0"], 1, log);
        Assert.That(result, Does.Not.Contain("Build succeeded."));
    }

    [TestCase("")]
    [TestCase("dotnet test exit code 0")]
    [TestCase("dotnet build exit code 0\nmore")]
    [TestCase("dotnet build exit code 1\ndotnet build exit code 0")]
    [TestCase("dotnet build exit code invalid")]
    public async Task Build_MissingOrInvalidStatusCannotGiveAPassingResult(string ending)
    {
        var result = await TestCli.Run(_root, ["diagnostics", "--build"], 1, Success + ending);
        Assert.That(result, Does.Contain("exit code").And.Not.Contain("succeeded"));
    }

    [Test]
    public async Task Build_KeepsFirstWarningAndErrorWithDistinctCountsAndLocalPaths()
    {
        var source = Path.Combine(_root, "Store.cs");
        var project = Path.Combine(_root, "Shop.csproj");
        var warning = $"{source}(3,5): warning CS0168: unused local [{project}]";
        var error = $"{source}(5,7): error CS0103: missing name [{project}]";
        var log = string.Join("\n", "   1>" + warning, "   2:3>" + error, "Build FAILED.", warning, error,
            "Other.cs(8,9): warning CS0219: unused", "Other.cs(9,5): error CS0029: incorrect type", "2 Error(s)");

        var output = await TestCli.Run(_root, ["diagnostics", "--build", "1"], 1, log);

        Assert.That(output.TrimEnd(), Is.EqualTo(string.Join(Environment.NewLine,
            "Store.cs(3,5): warning CS0168: unused local [Shop.csproj] (+1 more)",
            "Store.cs(5,7): error CS0103: missing name [Shop.csproj] (+1 more)", "Build FAILED.")));
    }
}
