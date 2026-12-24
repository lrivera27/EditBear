using NUnit.Framework;

namespace EditBear.Tests.BuildDiagnostics;

[TestFixture]
public class TestDiagnosticsCliTests
{
    private const string Start = "Test run for bin/Debug/net10.0/Delivery.Tests.dll (.NETCoreApp,Version=v10.0)";
    private const string Passed = "Passed!  - Failed:     0, Passed:    14, Skipped:     0, Total:    14, Duration: 8 ms - Delivery.Tests.dll (net10.0)";
    private const string Failure = "Failed!  - Failed:   1, Passed:   3, Skipped:   0, Total:   4, Duration: 60 ms - Delivery.Tests.dll (net10.0)";
    private const string Skipped = "Skipped! - Failed: 0, Passed: 0, Skipped: 4, Total: 4, Duration: < 1 ms - Delivery.Tests.dll (net10.0)";

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-test-report-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("\r\n")]
    [TestCase("\n")]
    public async Task PassingRun_DropsBuildNoiseAndIncludesSkips(string newline)
    {
        var partial = Passed.Replace("Skipped:     0", "Skipped:     2").Replace("Total:    14", "Total:    16");
        var log = string.Join(newline, "Tests -> bin/Tests.dll", Start, "A total of 1 test files matched the specified pattern.",
            "Skipped feature A", "Skipped feature B", partial);
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 0, log);

        Assert.That(output.Trim(), Is.EqualTo("14 passed, 2 skipped."));
        Assert.That(Directory.EnumerateFileSystemEntries(_root), Is.Empty);
    }

    [Test]
    public async Task ParallelProjects_PairEachStartWithItsOwnSummaryAndSumAllTargets()
    {
        var second = @"Test run for C:\src\A B\Tax Tests.dll (.NETCoreApp,Version=v10.0)";
        var tax = Passed.Replace("Delivery.Tests", "Tax Tests");
        var log = string.Join('\n', Start, second, Start, tax, Skipped, Passed);

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 0, log);
        Assert.That(output.Trim(), Is.EqualTo("28 passed, 4 skipped."));
    }

    [Test]
    public async Task FailedTests_KeepFirstAssertionAndSourceFrameAndCountOtherFailures()
    {
        var path = Path.Combine(_root, "PolicyTests.cs");
        File.WriteAllText(path, "private content that should never be read");
        var log = $"""
            {Start}
              Failed Boundary(29,False) [19 ms]
              Error Message:
                Assert.That(actual, Is.EqualTo(expected))
              Expected: False
              But was:  True

              Stack Trace:
                at PolicyTests.Boundary(Int32 quantity) in {path}:line 11
                at Later.Frame() in Later.cs:line 77
              Failed SomethingElse [1 ms]
              Error Message:
                A later assertion
            {Failure.Replace("1, Passed:   3", "2, Passed:   2")}
            """;

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "1"], 1, log);
        var expected = string.Join(Environment.NewLine, "Failed Boundary(29,False) [19 ms]",
            "Assert.That(actual, Is.EqualTo(expected))", "Expected: False", "But was:  True",
            "PolicyTests.cs:line 11", "2 failed, 2 passed.");
        Assert.That(output.Trim(), Is.EqualTo(expected));
    }

    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(17, 17)]
    [TestCase(256, 1)]
    [TestCase(-1, 1)]
    public async Task FailedSummary_NeverSucceedsAndKeepsNonzeroStatus(int status, int expected)
    {
        var output = await TestCli.Run(_root, ["diagnostics", "--test", status.ToString()], expected, Start + "\n" + Failure);
        Assert.That(output.Trim(), Is.EqualTo("1 failed, 3 passed."));
    }

    [TestCase("Case in Review", "PolicyTests.cs")]
    [TestCase("src", "Price in USD.cs")]
    public async Task StackFrame_KeepsTheEntireRelativeSourcePath(string directory, string name)
    {
        var relative = Path.Combine(directory, name);
        var path = Path.Combine(_root, relative);
        var log = string.Join('\n', Start, "Failed Boundary [3 ms]", "Stack Trace:",
            $"at Policy.Boundary() in {path}:line 11", Failure);

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "1"], 1, log);
        Assert.That(output, Does.Contain(relative + ":line 11").And.Not.Contain(_root));
    }

    [Test]
    public async Task StackFrame_DistinguishesQuotedPathsAndTestOutputFromTheFailureLocation()
    {
        var log = string.Join('\n', Start, "Failed Boundary [9 ms]", "Error Message:",
            "Expected: Change in Notice.cs:line 5", "But was: No change", "Standard Output Messages:",
            "at Log.Frame() in Unrelated.cs:line 7", "Stack Trace:", "at Runtime.Frame()",
            "at Policy.Boundary() in Case in Review/Tests.cs:line 14", Failure);

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "1"], 1, log);
        Assert.That(output, Does.Contain("Expected: Change in Notice.cs:line 5").And.Contain("But was: No change")
            .And.Contain("Case in Review/Tests.cs:line 14").And.Not.Contain("Unrelated.cs"));
    }

    [TestCase("No test matches the given testcase filter 'Other' in Test.dll", "No tests matched")]
    [TestCase("No test is available in Test.dll.", "No tests matched")]
    [TestCase("Test Run Aborted.", "Aborted")]
    [TestCase("Test Run Failed.", "Failed")]
    [TestCase("Build FAILED.", "FAILED")]
    [TestCase("Failed Example [11 ms]", "Example")]
    [TestCase("MSBUILD : error MSB1009: Project not found.", "MSB1009")]
    public async Task PassingTarget_CannotMaskAnotherFailure(string problem, string reason)
    {
        var log = string.Join("\n", Start, Passed, problem);
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 1, log);
        Assert.That(output, Does.Contain(reason).And.Not.Contain("14 passed."));
    }

    [Test]
    public async Task LaterProcessError_OverridesPassingSummary()
    {
        var log = Start + "\n" + Passed;
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "7"], 7, log);
        Assert.That(output, Does.Contain("exit 7").And.Not.Contain("14 passed."));
    }

    [TestCase(0, 0, "14 passed.")]
    [TestCase(2, 2, "exit 2")]
    public async Task StreamedStatus_RequiresTheActualResultAfterTheSummary(int status, int expected, string result)
    {
        var log = string.Join('\n', Start, Passed, "", $"dotnet test exit code {status}", "");
        var output = await TestCli.Run(_root, ["diagnostics", "--test"], expected, log);
        Assert.That(output, Does.Contain(result));
    }

    [TestCase("dotnet test exit code 0\nmore output")]
    [TestCase("dotnet test exit code 0\ndotnet test exit code 0")]
    [TestCase("dotnet test exit code 1\ndotnet test exit code 0")]
    [TestCase("dotnet test exit code unknown")]
    [TestCase("dotnet test exit code ")]
    [TestCase("dotnet test exit code 0\n\n")]
    public async Task InterruptedOrDuplicatedStream_NeverShowsSuccess(string ending)
    {
        var log = string.Join('\n', Start, Passed, ending);
        var output = await TestCli.Run(_root, ["diagnostics", "--test"], 1, log);
        Assert.That(output, Does.Contain("exit code").And.Not.Contain("14 passed."));
    }

    [Test]
    public async Task ExplicitAndStreamedStatuses_CannotOverrideEachOther()
    {
        var log = string.Join('\n', Start, Passed, "dotnet test exit code 1");
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 1, log);
        Assert.That(output, Does.Contain("exit code").And.Not.Contain("14 passed."));
    }

    [TestCase("")]
    [TestCase("Build succeeded.")]
    [TestCase(Start)]
    [TestCase(Passed)]
    [TestCase(Start + "\n" + Passed + "\n" + Passed)]
    [TestCase(Start + "\n" + Start + "\n" + Passed)]
    [TestCase(Start + "\nPassed! - not a summary")]
    [TestCase(Start + "\nPassed! - Failed: 1, Passed: 3, Skipped: 0, Total: 4, Duration: 0 ms - Delivery.Tests.dll (net10.0)")]
    [TestCase(Start + "\nPassed! - Failed: 0, Passed: 3, Skipped: 0, Total: 4, Duration: 0 ms - Delivery.Tests.dll (net10.0)")]
    [TestCase(Start + "\nPassed! - Failed: 0, Passed: 4, Skipped: 0, Total: 4, Duration: 0 ms - Other.dll (net10.0)")]
    [TestCase(Start + "\nPassed! - Failed: 0, Passed: 0, Skipped: 0, Total: 0, Duration: 0 ms - Delivery.Tests.dll (net10.0)")]
    [TestCase(Start + "\nPassed! - Failed: 0, Passed: 4294967297, Skipped: 0, Total: 1, Duration: 0 ms - Delivery.Tests.dll (net10.0)")]
    public async Task IncompleteOrInconsistentLog_RequiresReview(string log)
    {
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 1, log);
        Assert.That(output, Does.Contain("Incomplete or unknown"));
    }

    [Test]
    public async Task SkippedOnly_IsNotEvidenceOfExecutedTests()
    {
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 1, Start + "\n" + Skipped);
        Assert.That(output.Trim(), Is.EqualTo("No tests ran. 4 skipped."));
    }

    [Test]
    public async Task MissingStreamedStatus_RejectsAPassingTestLog()
    {
        var output = await TestCli.Run(_root, ["diagnostics", "--test"], 1, Start + "\n" + Passed);
        Assert.That(output, Does.Contain("exit code").And.Not.Contain("14 passed."));
    }

    [TestCase("--test", "missing")]
    [TestCase("--test", "0.0")]
    [TestCase("--test", "9999999999999")]
    [TestCase("--build", "missing")]
    public async Task InvalidExplicitStatus_IsRejectedBeforeReadingTheLog(string operation, string status)
    {
        // Keep stdin open. A bad argument must fail without waiting for a log or racing a pipe write
        using var process = TestCli.Start(_root, ["diagnostics", operation, status]);
        using var input = process.StandardInput;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(timeout.Token);

        Assert.That(process.ExitCode, Is.EqualTo(1));
        Assert.That(await stdout, Is.Empty);
        Assert.That(await stderr, Does.Contain(operation).And.Contain("exit code"));
    }

    [Test]
    public async Task PreTestFailure_ReportsTheCompilerLocationWithoutRepeatingTheProjectDirectory()
    {
        var path = Path.Combine(_root, "Delivery.cs");
        var project = Path.Combine(_root, "Shop.csproj");
        var error = $"{path}(7,28): error CS0103: The name 'limit' does not exist [{project}]";
        var output = await TestCli.Run(_root, ["diagnostics", "--test", "1"], 1, error);
        Assert.That(output, Does.Contain("Delivery.cs(7,28): error CS0103").And.Contain("[Shop.csproj]").And.Not.Contain(_root));
    }

    [Test]
    public async Task CheckedEdit_RejectsANewErrorWithAReusableRelativePath()
    {
        const string source = "class Delivery { bool Eligible(int n) => n >= 25; }";
        var shop = Directory.CreateDirectory(Path.Combine(_root, "Shop"));
        var file = Path.Combine(shop.FullName, "Delivery.cs");
        var relative = Path.Combine("Shop", "Delivery.cs");
        File.WriteAllText(file, source);
        File.WriteAllText(Path.Combine(shop.FullName, "Shop.csproj"), "<Project />");

        var log = await TestCli.Run(_root, ["--summary", "edit", relative, "--in", "Eligible",
            "--replace", "25", "missing", "--apply"], 1);

        Assert.That(log, Does.Contain(relative + "(1,").And.Contain("CS0103").And.Contain("No files written.")
            .And.Not.Contain(_root).And.Not.Contain("🐻"));
        Assert.That(File.ReadAllText(file), Is.EqualTo(source));
    }

    [Test]
    public async Task Warnings_KeepOneExampleAndCountWithoutTrimmingASiblingDirectory()
    {
        var other = _root + "-other";
        var first = Path.Combine(other, "Delivery.cs") + "(4,5): warning CS0168: unused variable";
        var log = string.Join('\n', first, "Delivery.cs(9,2): warning CS0219: redundant", Start, Passed);

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "0"], 0, log);
        Assert.That(output.Trim(), Is.EqualTo(first + " (+1 more)" + Environment.NewLine + "14 passed."));
    }

    [Test]
    public async Task LongFailure_ShowsABoundedExcerpt()
    {
        var log = string.Join('\n', Start, "Failed First [1 ms]", "Error Message:", new string('x', 5000),
            "Expected: 10", "But was: 9", "Stack Trace:", Failure);

        var output = await TestCli.Run(_root, ["diagnostics", "--test", "1"], 1, log);
        Assert.That(output, Has.Length.LessThan(400).And.Contains("...").And.Contains("Expected: 10").And.Contains("But was: 9"));
    }
}
