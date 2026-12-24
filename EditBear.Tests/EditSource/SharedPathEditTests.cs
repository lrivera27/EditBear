using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class SharedPathEditTests
{
    private const string Source = "class Policy { int Read() => 25; int Keep() => 25; }";
    private const string Shared = "Pricing/Policy.cs";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-shared-path-").FullName;
        foreach (var name in new List<string> { "Store1", "Store2", "Store3", "Store4", "Team A" })
        {
            Directory.CreateDirectory(Path.Combine(_root, name, "Pricing"));
            File.WriteAllText(Path.Combine(_root, name, "Shop.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(_root, name, Shared), Source);
        }
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Edit_SharesAFilePathAcrossExplicitProjectsAndPreservesPreviewPaths(string mode, bool apply)
    {
        var result = await TestCli.Run(_root, ["--summary", "edit", "--each", Shared, "Store1", "Store3", "Store2",
            "--in", "Read", "--replace", "25", "30", mode], 0);
        var expected = apply ? Source.Replace("Read() => 25", "Read() => 30") : Source;
        Assert.That(Read("Store1"), Is.EqualTo(expected));
        Assert.That(Read("Store2"), Is.EqualTo(expected));
        Assert.That(Read("Store3"), Is.EqualTo(expected));
        Assert.That(Read("Store4"), Is.EqualTo(Source));
        var lines = result.Replace('\\', '/').ReplaceLineEndings("\n");
        if (apply)
        {
            Assert.That(lines, Does.StartWith("Changed Pricing/Policy.cs in folders\n  Store{1..3}\n")
                .And.Contain("Verified 3 files"));
            return;
        }

        Assert.That(lines, Is.EqualTo("Would change Store1/Pricing/Policy.cs\nWould change Store3/Pricing/Policy.cs\n"
            + "Would change Store2/Pricing/Policy.cs\n"));
    }

    [TestCase("Store4", "Store1 Store2 Store4")]
    [TestCase("Team A", "Changed Team A/Pricing/Policy.cs")]
    public async Task Summary_PreservesGapsAndSpacedFoldersEvenForOrdinaryPaths(string third, string expected)
    {
        var result = await TestCli.Run(_root, ["--summary", "edit",
            "Store1/" + Shared, "Store2/" + Shared, third + "/" + Shared, "--replace=2", "25", "31", "--apply"], 0);

        Assert.That(result.Replace('\\', '/'), Does.Contain(expected).And.Not.Contain("Store3").And.Not.Contain("{"));
    }

    [TestCase("Store3", "Store{1..3}")]
    [TestCase("Store4", "Store1 Store2 Store4")]
    public async Task Summary_KeepsSharedPathsTogetherBesideAnIndependentFile(string last, string expected)
    {
        var separate = Path.Combine(_root, "Rules.cs");
        File.WriteAllText(separate, "class Rules { int Limit = 25; }");

        var result = await TestCli.Run(_root, ["--summary", "edit", "--each", Shared, "Store1", "Store2", last,
            "--in", "Read", "--replace", "25", "30", "--next", "Rules.cs", "--replace", "25", "30", "--apply"], 0);

        var lines = result.Replace('\\', '/').ReplaceLineEndings("\n");
        Assert.That(lines, Does.StartWith($"Changed Pricing/Policy.cs in folders\n  {expected}\nChanged Rules.cs\n")
            .And.Contain("Verified 4 files"));
        Assert.That(File.ReadAllText(separate), Is.EqualTo("class Rules { int Limit = 30; }"));
        var updated = Source.Replace("Read() => 25", "Read() => 30");
        Assert.That(Read("Store1"), Is.EqualTo(updated));
        Assert.That(Read("Store2"), Is.EqualTo(updated));
        Assert.That(Read(last), Is.EqualTo(updated));
        Assert.That(Read(last == "Store3" ? "Store4" : "Store3"), Is.EqualTo(Source));
    }

    [Test]
    public async Task Edit_MixesSharedAndOrdinaryPathsWithOneCheckAndWritePerFile()
    {
        var result = await TestCli.Run(_root, ["--summary", "edit", "Store2/Pricing/Policy.cs",
            "--in", "Read", "--replace", "25", "30", "--next", "--each", Shared, "Team A", "Store2",
            "--replace=2,1", "25", "40", "--apply"], 0);

        Assert.That(result, Does.Contain("Verified 2 files"));
        Assert.That(Read("Team A"), Is.EqualTo(Source.Replace("25", "40")));
        Assert.That(Read("Store2"), Is.EqualTo("class Policy { int Read() => 30; int Keep() => 40; }"));
    }

    [TestCase("../Store1/Pricing/Policy.cs", "Store2")]
    [TestCase("Pricing/*.cs", "Store2")]
    [TestCase(Shared, "Store?")]
    [TestCase(Shared, "Store1")]
    [TestCase(Shared, "Missing")]
    [TestCase("Shop.csproj", "Store2")]
    [TestCase("/Pricing/Policy.cs", "Store2")]
    [TestCase(@"C:\Pricing\Policy.cs", "Store2")]
    public async Task Edit_AmbiguousInvalidOrMissingPathsStopTheBatch(string path, string folder)
    {
        var error = await TestCli.Run(_root, ["--summary", "edit", "--each", path, "Store1", folder,
            "--in", "Read", "--replace", "25", "33", "--apply"], 1);

        Assert.That(error, Does.Not.Contain("Verified"));
        Assert.That(Read("Store1"), Is.EqualTo(Source));
        Assert.That(Read("Store2"), Is.EqualTo(Source));
    }

    [Test]
    public async Task Edit_LaterProjectsStillHaveToCompileBeforeTheFirstWrite()
    {
        File.WriteAllText(Path.Combine(_root, "Store1", "Limit.cs"), "class Limit { public const int Value = 30; }");

        var error = await TestCli.Run(_root, ["--summary", "edit", "--each", Shared, "Store1", "Store2",
            "--in", "Read", "--replace", "25", "Limit.Value", "--apply"], 1);

        Assert.That(error, Does.Contain("Store2").And.Contain("CS0103").And.Not.Contain("Verified"));
        Assert.That(Read("Store1"), Is.EqualTo(Source));
        Assert.That(Read("Store2"), Is.EqualTo(Source));
    }

    private string Read(string folder)
    {
        return File.ReadAllText(Path.Combine(_root, folder, Shared));
    }
}
