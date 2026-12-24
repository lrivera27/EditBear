using NUnit.Framework;

namespace EditBear.Tests.Reporting;

[TestFixture]
public class CompactPreviewTests
{
    private const string Source = "class Job { int Read() => 25; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-compact-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("8 9 10 11", "Job{8..11}")]
    [TestCase("1 3 4", "Job1 Job3 Job4")]
    [TestCase("01 02 03", "Job01 Job02 Job03")]
    [TestCase("1 2 3 2147483648", "Job1 Job2 Job2147483648 Job3")]
    public async Task CompactPreview_ListsTheExactNumberedSet(string suffixes, string expected)
    {
        var names = suffixes.Split(' ');
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Jobs"));
        foreach (var name in names)
        {
            File.WriteAllText(Path.Combine(folder.FullName, $"Job{name}.cs"), Source);
        }

        var lines = await Preview(["Jobs/Job*.cs", "--in", "Re*", "--replace", "25", "30"]);

        Assert.That(lines, Is.EqualTo("Each file matched 1 method for 'Re*'.\n"
            + $"Would change .cs files in Jobs\n  {expected}\nPreviewed {names.Length} files.\n"));
    }

    [Test]
    public async Task CompactPreview_SharesExactFolderSuffixesForVisualBasic()
    {
        foreach (var folder in new List<string> { "Store1", "Store2", "Store3", "Store4" })
        {
            var directory = Directory.CreateDirectory(Path.Combine(_root, folder, "Pricing"));
            File.WriteAllText(Path.Combine(directory.FullName, "Policy.vb"), "Class Policy\nDim Rate As Integer = 25\nEnd Class");
        }

        var lines = await Preview(["--each", "Pricing/Policy.vb", "Store2", "Store3", "Store1", "--replace", "25", "30"]);

        Assert.That(lines, Is.EqualTo("Would change Pricing/Policy.vb in folders\n  Store{1..3}\nPreviewed 3 files.\n"));
    }

    [TestCase("Job 3.cs")]
    [TestCase("Job{3..5}.cs")]
    public async Task CompactPreview_LeavesAmbiguousNamesExplicit(string name)
    {
        WriteJobs(name);

        var lines = await Preview(["Job1.cs", "Job2.cs", name, "--replace", "25", "30"]);

        Assert.That(lines, Does.StartWith($"Would change Job1.cs\nWould change Job2.cs\nWould change {name}\n"));
    }

    [TestCase("--replace=1,1,1 25 30")]
    [TestCase("--in=1,1,1 Re* --replace 25 30")]
    [TestCase("--replace-total 25 30")]
    [TestCase("--replace 25 30 --next Job1.cs --replace 30 40")]
    public async Task CompactPreview_RetainsIndividualPathsForOrderSensitiveEdits(string change)
    {
        WriteJobs();

        var lines = await Preview(["Job2.cs", "Job3.cs", "Job1.cs", .. change.Split(' ')]);

        Assert.That(lines, Does.EndWith("Would change Job2.cs\nWould change Job3.cs\nWould change Job1.cs\n"));
    }

    [Test]
    public async Task CompactPreview_ListsEveryUnevenMethodCount()
    {
        WriteJobs();
        File.WriteAllText(Path.Combine(_root, "Job2.cs"), "class Job { int Read() => 25; int ReadAll() => 25; }");

        var lines = await Preview(["Job*.cs", "--in", "Re*", "--replace", "25", "30"]);

        Assert.That(lines, Is.EqualTo("Job1.cs matched 1 method for 'Re*'.\nJob2.cs matched 2 methods for 'Re*'.\n"
            + "Job3.cs matched 1 method for 'Re*'.\nWould change Job1.cs\nWould change Job2.cs\nWould change Job3.cs\n"));
    }

    [TestCase("--apply")]
    [TestCase("")]
    public async Task CompactPreview_RequiresAnExplicitPreview(string mode)
    {
        WriteJobs();
        var args = new List<string> { "Job*.cs", "--replace", "25", "30" };
        if (mode.Length > 0)
        {
            args.Add(mode);
        }

        var error = await CheckOutput(args, 1);

        Assert.That(error, Does.Contain("--compact").And.Contain("--preview").And.Not.Contain("Would change"));
    }

    [Test]
    public async Task CompactPreview_StillReportsCompilerErrorsBeforeListingPaths()
    {
        File.WriteAllText(Path.Combine(_root, "Jobs.csproj"), "<Project />");
        for (var number = 1; number <= 3; number++)
        {
            var code = Source.Replace("class Job", $"class Job{number}");
            File.WriteAllText(Path.Combine(_root, $"Job{number}.cs"), code);
        }

        var error = await CheckOutput(["--check", "Job*.cs", "--replace", "25", "Missing", "--preview"], 1);

        Assert.That(error, Does.Contain("CS0103").And.Not.Contain("Would change").And.Not.Contain("Previewed"));
    }

    private void WriteJobs(string last = "Job3.cs")
    {
        File.WriteAllText(Path.Combine(_root, "Job1.cs"), Source);
        File.WriteAllText(Path.Combine(_root, "Job2.cs"), Source);
        File.WriteAllText(Path.Combine(_root, last), Source);
    }

    private Task<string> Preview(List<string> arguments)
    {
        return CheckOutput([.. arguments, "--preview"], 0);
    }

    private async Task<string> CheckOutput(List<string> arguments, int exitCode)
    {
        var originals = Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes);
        var start = arguments[0] == "--check" ? 1 : 0;
        arguments.Insert(start, "--compact");
        var output = await TestCli.Run(_root, ["--summary", "edit", .. arguments], exitCode);

        Assert.That(output, Does.Not.Contain("🐻").And.Not.Contain("Verified"));
        Assert.That(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), Is.EquivalentTo(originals.Keys));
        foreach (var source in originals)
        {
            Assert.That(File.ReadAllBytes(source.Key), Is.EqualTo(source.Value));
        }

        return output.Replace('\\', '/').ReplaceLineEndings("\n");
    }
}
