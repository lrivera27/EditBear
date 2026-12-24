using System.Diagnostics;
using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.BuildDiagnostics;

[TestFixture]
public class ValidationScriptTests
{
    private const string Source = "public class Shop { public int Read() => 25; }";
    private const string FileName = "My Shop.cs";
    private const string Target = "Test Suite.csproj";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear scripts ").FullName;
        File.WriteAllText(Path.Combine(_root, FileName), Source);
        // Exercise the SDK command and its real exit status without restoring a nested test suite
        File.WriteAllText(Path.Combine(_root, Target), """
            <Project>
              <Target Name="Build">
                <Warning Code="CHECK001" Text="First diagnostic" />
                <Warning Code="CHECK002" Text="Second diagnostic" />
              </Target>
              <Target Name="VSTest">
                <WriteLinesToFile File="runs.txt" Lines="$(Configuration)|$(VSTestTestCaseFilter)|$(VSTestNoBuild)" />
                <WriteLinesToFile File="workers.txt" Lines="$(MSBuildNodeCount)" />
                <Message Importance="high" Text="Test run for bin/Tests.dll (.NETCoreApp,Version=v10.0)" />
                <Message Importance="high" Text="Passed! - Failed: 0, Passed: 2, Skipped: 0, Total: 2, Duration: 6 ms - Tests.dll (net10.0)" />
                <Error Text="Failed after tests" Condition="Exists('fail')" />
              </Target>
            </Project>
            """);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(false)]
    [TestCase(true)]
    [TestCase(false, 1)]
    [TestCase(true, 4)]
    public async Task Fix_PreservesArgumentsAndKeepsTestStatusSeparateFromVerifiedEdits(bool failAfterTests, int? workers = null)
    {
        if (failAfterTests)
        {
            File.WriteAllText(Path.Combine(_root, "fail"), string.Empty);
        }

        var options = new List<string> { Target, "-c", "Release" };
        if (workers != null)
        {
            options.Add($"-m:{workers}");
        }

        options.AddRange(["--filter", "Test A|Test B", FileName, "--in", "Read", "--replace", "25", "25 + 5", "--apply"]);
        var result = await Run("fix", options, failAfterTests ? 1 : 0);

        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source.Replace("25", "25 + 5")));
        var runs = File.ReadAllLines(Path.Combine(_root, "runs.txt")).ToList();
        Assert.That(runs, Has.Count.EqualTo(1));
        Assert.That(runs[0], Does.Match("^Release[|]Test A[|]Test B[|]([Ff]alse)?$"));
        Assert.That(result, Does.Contain("🐻 EditBear").And.Contain(FileName).And.Contain("Verified 1 file"));
        if (workers is int count)
        {
            var observed = File.ReadAllLines(Path.Combine(_root, "workers.txt")).ToList();
            Assert.That(observed, Is.EqualTo(new List<string> { count.ToString() }));
        }

        if (failAfterTests)
        {
            Assert.That(result, Does.Contain("Failed after tests").And.Not.Contain("2 passed."));
            return;
        }

        Assert.That(result.TrimEnd(), Does.EndWith("2 passed."));
    }

    [TestCase("-m:")]
    [TestCase("-m:0")]
    [TestCase("-m:1025")]
    [TestCase("-m:99999999999999")]
    [TestCase("-m:2 --no-build")]
    [TestCase("-m:4", "-m:1")]
    public async Task Fix_RejectsInvalidOrDuplicateWorkerLimitsBeforeEditing(string limit, string? duplicate = null)
    {
        var options = new List<string> { Target, limit, "-c", "Release" };
        if (duplicate != null)
        {
            options.Add(duplicate);
        }

        options.AddRange([FileName, "--replace", "25", "30", "--apply"]);
        var result = await Run("fix", options, 1);

        Assert.That(result, Does.Contain("MSBuild worker limit").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source));
        Assert.That(File.Exists(Path.Combine(_root, "runs.txt")), Is.False);
    }

    [TestCase(Target, "30", "--preview", "--apply")]
    [TestCase(Target, "missing", "--apply", "CS0103")]
    [TestCase("absent.csproj", "30", "--apply", "test project")]
    [TestCase("old.dll", "30", "--apply", "test project")]
    public async Task Fix_StopsBeforeWritingOrTesting(string target, string change, string mode, string reason)
    {
        File.WriteAllText(Path.Combine(_root, "old.dll"), string.Empty);

        var result = await Run("fix", [target, FileName, "--in", "Read", "--replace", "25", change, mode], 1);

        Assert.That(result, Does.Contain(reason).And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source));
        Assert.That(File.Exists(Path.Combine(_root, "runs.txt")), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Fix_BuildOnlyChecksTheEditedSourceAndKeepsTheBuildStatusSeparate(bool fail)
    {
        var error = fail ? "<Error Code=\"END999\" Text=\"Build stopped\" />" : string.Empty;
        File.WriteAllText(Path.Combine(_root, Target), $"""
            <Project>
              <Target Name="Build">
                <ReadLinesFromFile File="{FileName}">
                  <Output TaskParameter="Lines" ItemName="Source" />
                </ReadLinesFromFile>
                <WriteLinesToFile File="built.txt" Lines="$(Configuration)|$(MSBuildNodeCount);@(Source)" />
                <Warning Code="CHECK001" Text="First diagnostic" />
                {error}
              </Target>
              <Target Name="VSTest">
                <Error Text="Unexpected test run" />
              </Target>
            </Project>
            """);

        var result = await Run("fix", ["--build-only", Target, "-c", "Release", "-m:2",
            FileName, "--in", "Read", "--replace", "25", "30", "--apply"], fail ? 1 : 0);

        Assert.That(result, Does.Contain("Verified 1 file").And.Contain("CHECK001").And.Not.Contain("passed."));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source.Replace("25", "30")));
        var built = File.ReadAllText(Path.Combine(_root, "built.txt"));
        Assert.That(built, Does.StartWith("Release|2").And.Contain("=> 30"));
        if (fail)
        {
            Assert.That(result.TrimEnd(), Does.Contain("END999").And.EndWith("Build FAILED."));
            return;
        }

        Assert.That(result.TrimEnd(), Does.EndWith("Build succeeded."));
    }

    [TestCase("CS0103", "Missing", "--apply")]
    [TestCase("--apply", "30", "--preview")]
    public async Task Fix_BuildOnlyStopsOnEditFailure(string error, string value, string mode)
    {
        var output = await Run("fix", ["--build-only", Target, FileName, "--replace", "25", value, mode], 1);

        Assert.That(output, Does.Contain(error).And.Not.Contain("CHECK001").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source));
    }

    [TestCase("--filter", "Suite", "only with tests")]
    [TestCase("-m:3", "-m:1", "MSBuild worker limit")]
    [TestCase("-c", "--filter", "Supply one value")]
    public async Task Fix_BuildOnlyRejectsIncompatibleOptionsBeforeEditing(string option, string value, string message)
    {
        var result = await Run("fix", ["--build-only", Target, option, value, FileName, "--replace", "25", "30", "--apply"], 1);

        Assert.That(result, Does.Contain(message).And.Not.Contain("CHECK001").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source));
    }

    [Test]
    public async Task BuildOnly_RefusesASuccessfulExitWithoutABuildSummary()
    {
        var result = await Run("test", ["--build-only", Target, "-noconsolelogger"], 1);

        Assert.That(result, Does.Contain("Unknown build result").And.Not.Contain("Build succeeded."));
    }

    [Test]
    public async Task BuildOnly_ReportsUniqueWarningsWithoutInvokingTests()
    {
        var result = await Run("test", ["--build-only", Target], 0);

        Assert.That(result.TrimEnd(), Does.Contain("CHECK001").And.Contain("(+1 more)").And.EndWith("Build succeeded."));
        Assert.That(result, Does.Not.Contain("CHECK002").And.Not.Contain("passed.").And.Not.Contain(_root));
        Assert.That(File.Exists(Path.Combine(_root, "runs.txt")), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BuildOnly_PreservesEveryWarningAndTheFinalStatusInALongLog(bool fail)
    {
        const int warnings = 400;
        var messages = Enumerable.Range(1, warnings).Select(index =>
            $"<Warning Code=\"CHECK001\" Text=\"Warning number {index}\" />");
        var last = fail ? "<Error Code=\"CHECK999\" Text=\"Last diagnostic\" />" : string.Empty;
        File.WriteAllText(Path.Combine(_root, Target), $"""
            <Project>
              <Target Name="Build">
                {string.Join(Environment.NewLine, messages)}
                {last}
              </Target>
            </Project>
            """);

        var result = await Run("test", ["--build-only", Target], fail ? 1 : 0);

        Assert.That(result, Does.Contain("Warning number 1 ").And.Contain($"(+{warnings - 1} more)"));
        Assert.That(result, Does.Not.Contain("Warning number 2 "));
        if (fail)
        {
            Assert.That(result.TrimEnd(), Does.Contain("CHECK999").And.Contain("Last diagnostic").And.EndWith("Build FAILED."));
            return;
        }

        Assert.That(result.TrimEnd(), Does.EndWith("Build succeeded."));
    }

    [TestCase("--filter", "-c")]
    [TestCase("--filter", "-m:4")]
    [TestCase("-c", "--no-build")]
    [TestCase("--filter", "--build-only")]
    public async Task Fix_MissingOptionValueCannotTurnOffBuildingOrTesting(string option, string next)
    {
        var result = await Run("fix", [Target, option, next, FileName, "--in", "Read", "--replace", "25", "30", "--apply"], 1);

        Assert.That(result, Does.Contain("Supply one value"));
        Assert.That(File.ReadAllText(Path.Combine(_root, FileName)), Is.EqualTo(Source));
        Assert.That(File.Exists(Path.Combine(_root, "runs.txt")), Is.False);
    }

    [Test]
    public async Task Test_ReportsErrorsBeforeAnyAssemblyStarts()
    {
        var result = await Run("test", ["absent.csproj"], 1);

        Assert.That(result, Does.Contain("MSB1009").And.Not.Contain("passed."));
    }

    private async Task<string> Run(string command, List<string> arguments, int expectedExit)
    {
        var windows = OperatingSystem.IsWindows();
        var start = new ProcessStartInfo(windows ? "pwsh" : "sh")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (windows)
        {
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-File");
        }

        var binary = new FileInfo(TestCli.CliPath);
        var folder = binary.DirectoryName ?? throw new InvalidOperationException("Missing CLI directory.");
        var name = command + (windows ? ".ps1" : ".sh");
        var script = Path.Combine(folder, name);
        start.ArgumentList.Add(script);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en-US";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start shell.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        var output = await stdout + await stderr;
        Assert.That(process.ExitCode, Is.EqualTo(expectedExit), output);
        return output;
    }
}
