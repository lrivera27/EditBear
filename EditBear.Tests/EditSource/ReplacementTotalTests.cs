using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class ReplacementTotalTests
{
    private const string First = "class First { int Price() => 25; }";
    private const string Second = "class Second { int Price() => 25 + 25; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-totals-").FullName;
        File.WriteAllText(Path.Combine(_root, "Item1.cs"), First);
        File.WriteAllText(Path.Combine(_root, "Item2.cs"), Second);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Edit_PreviewsAndChecksEachTotalAcrossUnevenFiles(bool project)
    {
        if (project)
        {
            File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");
        }

        var preview = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total", "25", "30",
            "--replace-total", "First", "Order", "--preview"], 0);

        Assert.That(preview, Does.Contain("--replace-total=3").And.Contain("--replace-total=1"));
        AssertUnchanged();

        var result = await TestCli.Run(_root, ["--summary", "edit", "Item?.cs", "--replace-total=3", "25", "30",
            "--replace-total=1", "First", "Order", "--apply"], 0);

        Assert.That(result, Does.Contain("4 replacements").And.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item1.cs")), Is.EqualTo(First.Replace("25", "30").Replace("First", "Order")));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item2.cs")), Is.EqualTo(Second.Replace("25", "30")));
    }

    [TestCase("--replace-total=1", "expected 1")]
    [TestCase("--replace-total=4", "expected 4")]
    [TestCase("--replace-total", "--preview")]
    [TestCase("--replace-total=0", "positive")]
    [TestCase("--replace-total=1,2", "positive")]
    [TestCase("--replace-total=", "positive")]
    public async Task Edit_MissingOrWrongTotalLeavesEarlierGroupsUnwritten(string operation, string message)
    {
        var result = await TestCli.Run(_root, ["--summary", "edit", "Item1.cs", "--replace", "First", "Order",
            "--next", "Item1.cs", "Item2.cs", operation, "25", "40", "--apply"], 1);

        Assert.That(result, Does.Contain(message).IgnoreCase.And.Not.Contain("Verified"));
        AssertUnchanged();
    }

    [Test]
    public async Task Edit_CountsTheResultsOfEarlierGroupsAndKeepsSeparateTotals()
    {
        var result = await TestCli.Run(_root, ["--summary", "edit", "Item1.cs", "--replace-total=1", "25", "25 + 25",
            "--next", "Item1.cs", "Item2.cs", "--replace-total=4", "25", "5", "--apply"], 0);

        Assert.That(result, Does.Contain("5 replacements").And.Contain("Verified 2 files"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item1.cs")), Does.Contain("=> 5 + 5;"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item2.cs")), Does.Contain("=> 5 + 5;"));
    }

    [Test]
    public async Task Edit_OneTotalCanCoverCheckedCSharpAndLooseVisualBasic()
    {
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");
        var legacy = Path.Combine(_root, "Legacy.vb");
        File.WriteAllText(legacy, "Class Legacy\r\nDim amount As Integer = 25\r\nEnd Class\r\n");

        var result = await TestCli.Run(_root, ["--summary", "edit", "Item?.cs", "Legacy.vb",
            "--replace-total=4", "25", "32", "--apply"], 0);

        Assert.That(result, Does.Contain("4 replacements").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(legacy), Is.EqualTo("Class Legacy\r\nDim amount As Integer = 32\r\nEnd Class\r\n"));
    }

    [TestCase("25", "25 + 1")]
    [TestCase("Missing", "Other")]
    public async Task Edit_EachDirectiveHasItsOwnGuardEvenWhenOtherChangesMatch(string old, string updated)
    {
        var result = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total=2", "Price", "Cost",
            "--replace-total=1", old, updated, "--apply"], 1);

        Assert.That(result, Does.Contain("Change 2").And.Contain("expected"));
        AssertUnchanged();
    }

    [Test]
    public async Task Edit_AggregateMatchingStillRejectsAmbiguousOrIncompletePlans()
    {
        await TestCli.Run(_root, ["edit", "Item?.cs", "--replace", "25", "45", "--apply"], 1);
        await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total=1", "First", "Order", "--apply"], 1);
        await TestCli.Run(_root, ["edit", "Item?.cs", "--in", "Price", "--replace-total=3", "25", "45", "--apply"], 1);

        AssertUnchanged();
    }

    [Test]
    public async Task Edit_TotalCountsInactiveTextAndRefusesAnInvalidBranch()
    {
        File.WriteAllText(Path.Combine(_root, "App.csproj"), "<Project />");
        var guarded = Path.Combine(_root, "Item3.cs");
        const string source = "#if FEATURE\nclass Other { int Read() => 25; }\n#endif";
        File.WriteAllText(guarded, source);

        var preview = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total", "25", "100", "--preview"], 0);
        var error = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total=4", "25", "100",
            "--replace-total=1", "Read() => 100", "Read() => Missing", "--apply"], 1);

        Assert.That(preview, Does.Contain("--replace-total=4"));
        Assert.That(error, Does.Contain("CS0103"));
        Assert.That(File.ReadAllText(guarded), Is.EqualTo(source));
        AssertUnchanged();
    }

    [TestCase("--replace-total=2", 1)]
    [TestCase("--replace-total", 1)]
    [TestCase("--replace-total=3", 0)]
    public async Task Refactor_ValidatesTheTotalBeforeWritingAnyStep(string operation, int exit)
    {
        var result = await TestCli.Run(_root, ["refactor", "edit", "Item?.cs", operation, "25", "18",
            "--then", "edit", "Item1.cs", "--replace", "First", "Order", "--apply"], exit);
        if (exit != 0)
        {
            AssertUnchanged();
            return;
        }

        Assert.That(result, Does.Contain("Item1.cs").And.Contain("Item2.cs"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item1.cs")), Does.Contain("class Order").And.Contain("=> 18;"));
    }

    [Test]
    public async Task Edit_CountsAreRecheckedWhenTheSourceChangesAfterPreview()
    {
        var path = Path.Combine(_root, "Item1.cs");
        var changed = First.Replace("25", "25 + 25");
        var preview = await TestCli.Run(_root, ["edit", "--details", "Item?.cs", "--replace-total", "25", "99", "--preview"], 0);
        Assert.That(preview, Does.Contain("--replace-total=3").And.Contain("Item1.cs").And.Contain("Item2.cs"));
        Assert.That(preview, Does.Contain("Change 1 matched 1").And.Contain("Change 1 matched 2"));
        File.WriteAllText(path, changed);

        var result = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total=3", "25", "99", "--apply"], 1);

        Assert.That(result, Does.Contain("expected 3").And.Contain("found 4"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(changed));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item2.cs")), Is.EqualTo(Second));
    }

    [Test]
    public async Task Preview_RejectsATotalWithNoMatchesEvenIfAnotherOperationChangesEveryFile()
    {
        var result = await TestCli.Run(_root, ["edit", "Item?.cs", "--replace-total", "Price", "Cost",
            "--replace-total", "Missing", "Changed", "--preview"], 1);

        Assert.That(result, Does.Contain("Change 2").And.Contain("no exact match"));
        AssertUnchanged();
    }

    [Test]
    public async Task Edit_RefusesOverlappingMatchesAcrossTheGroup()
    {
        var path = Path.Combine(_root, "Item1.cs");
        var changed = First.Replace("25", "222");
        File.WriteAllText(path, changed);

        var error = await TestCli.Run(_root, ["edit", "Item1.cs", "--replace-total=2", "22", "33", "--apply"], 1);

        Assert.That(error, Does.Contain("overlapping"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(changed));
    }

    [Test]
    public async Task Refactor_ReportsIndependentCountsInPreview()
    {
        var preview = await TestCli.Run(_root, ["refactor", "edit", "Item?.cs", "--replace-total", "25", "14",
            "--then", "edit", "Item?.cs", "--replace-total", "Price", "Cost", "--preview"], 0);

        Assert.That(preview, Does.Contain("--replace-total=3").And.Contain("--replace-total=2"));
        AssertUnchanged();
    }

    [Test]
    public async Task Help_ShowsThePreviewAndApplyForms()
    {
        var help = await TestCli.Run(_root, ["edit", "--help", "replace-total"], 0);

        Assert.That(help, Does.Contain("--replace-total ").And.Contain("--preview").And.Contain("--replace-total=").And.Contain("--apply"));
    }

    private void AssertUnchanged()
    {
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item1.cs")), Is.EqualTo(First));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Item2.cs")), Is.EqualTo(Second));
    }
}
