using System.Globalization;
using NUnit.Framework;

namespace EditBear.Tests.Shared.Profiling;

public class WorkflowProfilingTests
{
    private string root = string.Empty;
    private string profiles = string.Empty;

    [SetUp]
    public void SetUp()
    {
        var directory = Directory.CreateTempSubdirectory("editbear-profiling-");
        root = directory.FullName;
        var output = directory.CreateSubdirectory("profiles");
        profiles = output.FullName;
        var source = Path.Combine(root, "Paint.cs");
        File.WriteAllText(source, "class CoralPaint { public int Shade() => 73; }");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(root, recursive: true);
    }

    [Test]
    public async Task ProfilingKeepsPreviewOutputUnchanged()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Paint.cs", "--replace", "73", "81", "--preview" };

        // Act
        var sut = await TestCli.Run(root, arguments, 0, profileDirectory: profiles);

        // Assert
        Assert.That(sut.ReplaceLineEndings("\n"), Is.EqualTo("Would change Paint.cs\n"));
    }

    [Test]
    public async Task UnavailableDirectoryDoesNotFailTheCommand()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Paint.cs", "--replace", "73", "81", "--preview" };
        var unavailable = Path.Combine(root, "Paint.cs");

        // Act
        var sut = await TestCli.Run(root, arguments, 0, profileDirectory: unavailable);

        // Assert
        var lines = sut.ReplaceLineEndings("\n");

        Assert.That(lines, Is.EqualTo("Would change Paint.cs\n"));
    }

    [Test]
    public async Task RepeatedStepsHaveSeparateMeasurements()
    {
        // Arrange
        var arguments = new List<string> { "inspect", "Paint.cs", "--next", "Paint.cs", "--outline" };

        // Act
        await TestCli.Run(root, arguments, 0, profileDirectory: profiles);

        // Assert
        var sut = Records()
            .Where(fields => fields[2] == "InspectOrchestrator")
            .Select(fields => fields[0])
            .Distinct()
            .ToList();

        Assert.That(sut, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task EachStepAppearsOnceUnderItsParent()
    {
        // Arrange
        var arguments = new List<string> { "focus", "CoralPaint" };

        // Act
        await TestCli.Run(root, arguments, 0, profileDirectory: profiles);

        // Assert
        var sut = Records()
            .Select(fields => string.Join(",", fields[..5]))
            .ToList();

        Assert.That(sut, Is.EqualTo(new[]
        {
            "1,,DiscoveryCommand,command,success",
            "2,1,FocusOrchestrator,direct,success",
            "3,2,ParseFocusArgumentsUseCase,direct,success",
            "4,2,ParseFocusQueryUseCase,direct,success",
            "5,2,DiscoverFilesUseCase,direct,success",
            "6,2,PrepareFocusFilesUseCase,combined,success",
            "7,2,FindFocusCandidatesUseCase,combined,success",
            "8,2,SelectFocusExcerptsUseCase,bind,success"
        }));
    }

    [TestCase("focus", "--unknown", ",FindFocusCandidatesUseCase,combined,skipped,0.0000,0.0000,0,0")]
    [TestCase("focus", "--unknown", ",SelectFocusExcerptsUseCase,bind,skipped,0.0000,0.0000,0,0")]
    [TestCase("definition", "missing", ",DefinitionOrchestrator,result,skipped,0.0000,0.0000,0,0")]
    public async Task FailedInputsSkipDependentWork(string verb, string argument, string expected)
    {
        // Arrange
        var arguments = new List<string> { verb, argument };

        // Act
        await TestCli.Run(root, arguments, 1, profileDirectory: profiles);

        // Assert
        var sut = Profile();

        Assert.That(sut, Does.Contain(expected));
    }

    [Test]
    public async Task FailureKeepsArgumentsAndDiagnosticsOutOfTheProfile()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Paint.cs", "--replace", "HiddenArgument", "81", "--preview" };

        // Act
        await TestCli.Run(root, arguments, 1, profileDirectory: profiles);

        // Assert
        var sut = Profile();

        Assert.That(sut, Does.Contain(",PlanEditingUseCase,direct,failure,"));
        Assert.That(sut, Does.Not.Contain("Paint.cs").And.Not.Contain("CoralPaint").And.Not.Contain("HiddenArgument"));
        Assert.That(sut, Does.Not.Contain(root).And.Not.Contain("No change"));
    }

    [Test]
    public async Task SelfAllocationsAccountForTheCommandExactlyOnce()
    {
        // Arrange
        var arguments = new List<string> { "focus", "CoralPaint" };

        // Act
        await TestCli.Run(root, arguments, 0, profileDirectory: profiles);

        // Assert
        var records = Records();
        var total = long.Parse(records[0][7], CultureInfo.InvariantCulture);
        var sut = records.Sum(fields => long.Parse(fields[8], CultureInfo.InvariantCulture));

        Assert.That(total, Is.Positive);
        Assert.That(sut, Is.EqualTo(total));
    }

    [Test]
    public async Task SelfTimeAccountsForTheCommandWithinRoundingPrecision()
    {
        // Arrange
        var arguments = new List<string> { "focus", "CoralPaint" };

        // Act
        await TestCli.Run(root, arguments, 0, profileDirectory: profiles);

        // Assert
        var records = Records();
        var total = decimal.Parse(records[0][5], CultureInfo.InvariantCulture);
        var sut = records.Sum(fields => decimal.Parse(fields[6], CultureInfo.InvariantCulture));

        Assert.That(total, Is.Positive);
        Assert.That(sut, Is
            .EqualTo(total)
            .Within(0.001m));
    }

    private List<List<string>> Records()
    {
        var text = Profile();
        var lines = text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        return lines
            .Skip(1)
            .Select(line => line
                .Split(',')
                .ToList())
            .ToList();
    }

    private string Profile()
    {
        var files = Directory.GetFiles(profiles, "editbear-*.csv");
        var path = files.Single();

        return File.ReadAllText(path);
    }
}
