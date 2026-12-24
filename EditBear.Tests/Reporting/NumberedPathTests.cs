using NUnit.Framework;

namespace EditBear.Tests.Reporting;

[TestFixture]
public class NumberedPathTests
{
    private const string Source = "class Order { int Quantity = 25; }";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-series-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("9 1 3 2 10 11 7 6", "", "Order{1..3} Order6 Order7 Order{9..11}")]
    [TestCase("1 10 11 12 3 4 5", "Tests", "Order1Tests Order{3..5}Tests Order{10..12}Tests")]
    [TestCase("2 0 1 4", ".Designer", "Order{0..2}.Designer Order4.Designer")]
    [TestCase("10 9 8", "Handler", "Order{8..10}Handler")]
    [TestCase("9 2 3 1 01", "Part", "Order9Part Order2Part Order3Part Order1Part Order01Part")]
    [TestCase("5 7 1 2", "Work", "Order5Work Order7Work Order1Work Order2Work")]
    [TestCase("9 1 2 3 2147483648", "", "Order9 Order1 Order2 Order3 Order2147483648")]
    [TestCase("2147483646 0 2147483645 2147483647", "", "Order0 Order{2147483645..2147483647}")]
    public async Task Ranges_MatchThePreviewAndVerifiedFiles(string values, string suffix, string expected)
    {
        var paths = values.Split(' ').Select(number => $"Order{number}{suffix}.cs").ToList();
        foreach (var path in paths)
        {
            File.WriteAllText(Path.Combine(_root, path), Source);
        }

        var original = await TestCli.Run(_root, ["edit", .. paths, "--replace", "25", "30", "--preview"], 0);
        var preview = await TestCli.Run(_root, ["edit", "--compact", .. paths, "--replace", "25", "30", "--preview"], 0);

        Assert.That(original.ReplaceLineEndings("\n"), Is.EqualTo(string.Concat(paths.Select(path => $"Would change {path}\n"))));
        Assert.That(preview.ReplaceLineEndings("\n"), Is.EqualTo($"Would change .cs files\n  {expected}\nPreviewed {paths.Count} files.\n"));
        foreach (var path in paths)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, path)), Is.EqualTo(Source));
        }

        var receipt = await TestCli.Run(_root, ["--summary", "edit", .. paths, "--replace", "25", "30", "--apply"], 0);

        Assert.That(receipt.ReplaceLineEndings("\n"), Does.StartWith($"Changed .cs files\n  {expected}\n"));
        Assert.That(receipt, Does.Contain($"Verified {paths.Count} files"));
        foreach (var path in paths)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, path)), Is.EqualTo(Source.Replace("25", "30")));
        }
    }

    [Test]
    public async Task FolderRanges_KeepARealGapAndAnUnselectedFile()
    {
        var folders = new List<string> { "Api1East", "Api3East", "Api5East", "Api6East", "Api7East", "Api2East" };
        const string skipped = "Api4East";
        const string source = "Class Job\nDim Limit As Integer = 25\nEnd Class";
        foreach (var name in folders.Append(skipped))
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, name, "Store"));
            File.WriteAllText(Path.Combine(folder.FullName, "Policy.vb"), source);
        }

        var args = new List<string> { "--each", "Store/Policy.vb" };
        args.AddRange(folders);
        args.AddRange(["--replace", "25", "30"]);
        var preview = await TestCli.Run(_root, ["edit", "--compact", .. args, "--preview"], 0);
        var receipt = await TestCli.Run(_root, ["--summary", "edit", .. args, "--apply"], 0);

        const string selection = "Store/Policy.vb in folders\n  Api{1..3}East Api{5..7}East\n";
        Assert.That(preview.Replace('\\', '/').ReplaceLineEndings("\n"), Is.EqualTo("Would change " + selection + "Previewed 6 files.\n"));
        Assert.That(receipt.Replace('\\', '/').ReplaceLineEndings("\n"), Does.StartWith("Changed " + selection).And.Contain("Verified 6 files"));
        Assert.That(File.ReadAllText(Path.Combine(_root, skipped, "Store", "Policy.vb")), Is.EqualTo(source));
        foreach (var name in folders)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, name, "Store", "Policy.vb")), Is.EqualTo(source.Replace("25", "30")));
        }
    }

    [TestCase("Delivery.cs Pickup.cs")]
    [TestCase("Delivery.cs Pickup.cs Express.cs")]
    public async Task RepeatedFolders_KeepEachSharedFileAndTheVerifiedCount(string filenames)
    {
        var folders = Enumerable.Range(1, 8).Select(i => $"Shop{i}").ToList();
        var files = filenames.Split(' ').ToList();
        var paths = WriteFiles(folders, files);

        var preview = await TestCli.Run(_root, ["edit", "--compact", .. paths, "--replace", "25", "30", "--preview"], 0);
        var listing = string.Concat(files.Select(name => $"Would change {name} in folders\n  Shop{{1..8}}\n"));
        Assert.That(preview.ReplaceLineEndings("\n"), Is.EqualTo(listing + $"Previewed {paths.Count} files.\n"));

        var request = new List<string> { "--summary", "edit" };
        foreach (var filename in files)
        {
            request.AddRange(["--each", filename, .. folders, "--replace", "25", "30", "--next"]);
        }
        request[^1] = "--apply";

        var receipt = await TestCli.Run(_root, request, 0);

        Assert.That(receipt.ReplaceLineEndings("\n"), Does.StartWith(listing.Replace("Would change", "Changed"))
            .And.Contain($"made {paths.Count} replacements. Verified {paths.Count} files"));
        foreach (var path in paths)
        {
            Assert.That(File.ReadAllText(Path.Combine(_root, path)), Is.EqualTo(Source.Replace("25", "30")));
        }
    }

    [Test]
    public async Task RepeatedFolders_KeepShorterDirectoryListsWhenFolderNamesAreLong()
    {
        var folders = "ABCD".Select(letter => $"WarehouseWithSeveralLongNames{letter}").ToList();
        var paths = WriteFiles(folders, ["A.cs", "B.cs", "C.cs"]);

        var preview = await TestCli.Run(_root, ["edit", "--compact", .. paths, "--replace", "25", "30", "--preview"], 0);

        var listing = string.Concat(folders.Select(name => $"Would change .cs files in {name}\n  A B C\n"));
        Assert.That(preview.ReplaceLineEndings("\n"), Is.EqualTo(listing + $"Previewed {paths.Count} files.\n"));
    }

    private List<string> WriteFiles(List<string> folders, List<string> files)
    {
        foreach (var folder in folders)
        {
            Directory.CreateDirectory(Path.Combine(_root, folder));
        }

        var paths = files.SelectMany(file => folders.Select(folder => Path.Combine(folder, file))).ToList();
        foreach (var path in paths)
        {
            File.WriteAllText(Path.Combine(_root, path), Source);
        }

        return paths;
    }
}
