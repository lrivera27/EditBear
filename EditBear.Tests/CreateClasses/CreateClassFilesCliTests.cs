using NUnit.Framework;

namespace EditBear.Tests.CreateClasses;

[TestFixture]
public class CreateClassFilesCliTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-classes-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Groups_PreserveOrderAndIndependentOptions(string mode, bool write)
    {
        var output = await TestCli.Run(_root,
            ["create-classes", "Generated Files", "Sample.Services", "OrderService", "ReceiptService",
                "--internal", "--sealed", "--next", "Models", "Sample", "Catalog", mode], 0);

        var label = write ? "Changed" : "Would change";
        var expected = new List<string>
        {
            $"{label} {Path.Combine("Generated Files", "OrderService.cs")}",
            $"{label} {Path.Combine("Generated Files", "ReceiptService.cs")}",
            $"{label} {Path.Combine("Models", "Catalog.cs")}",
        };
        if (!write)
        {
            Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
            Assert.That(output.TrimEnd().ReplaceLineEndings("\n").Split('\n'), Is.EqualTo(expected));
            return;
        }

        expected.Add("Verified 3 written files against the plan.");
        Assert.That(output.TrimEnd().ReplaceLineEndings("\n").Split('\n'), Is.EqualTo(expected));
        List<string> services = ["OrderService", "ReceiptService"];
        foreach (var name in services)
        {
            var path = Path.Combine(_root, "Generated Files", name + ".cs");
            Assert.That(File.ReadAllText(path), Is.EqualTo($"namespace Sample.Services;\n\ninternal sealed class {name}\n{{\n}}\n"));
        }

        var catalog = File.ReadAllText(Path.Combine(_root, "Models", "Catalog.cs"));
        Assert.That(catalog, Is.EqualTo("namespace Sample;\n\npublic class Catalog\n{\n}\n"));
    }

    [Test]
    public async Task ReservedDeviceName_FollowsPlatformRules()
    {
        List<string> arguments = ["create-classes", "Generated", "Sample", "Item",
            "--next", "Models", "Sample", "CON", "--apply"];
        if (OperatingSystem.IsWindows())
        {
            var error = await TestCli.Run(_root, arguments, 1);
            Assert.That(error, Does.Contain("reserved"));
            Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            await TestCli.Run(_root, arguments, 0);
            Assert.That(File.Exists(Path.Combine(_root, "Generated", "Item.cs")), Is.True);
            Assert.That(File.Exists(Path.Combine(_root, "Models", "CON.cs")), Is.True);
            return;
        }

        Assert.Ignore("Device name behavior is checked on Windows and Linux.");
    }

    [TestCase("Models Sample.class Catalog", "namespace")]
    [TestCase("Models 1Sample Catalog", "namespace")]
    [TestCase("Models Sample catalog", "Invalid class name")]
    [TestCase("Models Sample.class catalog", "Invalid class name")]
    [TestCase("Models Sample Catalog CATALOG", "Multiple class names")]
    [TestCase("Models Sample Catalog --partial", "Unknown class option")]
    [TestCase("Catalog --namespace Sample --directory Models", "create-classes Directory Namespace Name")]
    [TestCase("Generated/./ Sample Item", "affected by multiple steps")]
    [TestCase("Generated/Item.cs Sample Nested", "affected by multiple steps")]
    [TestCase("Models Sample", "Usage")]
    [TestCase("--next", "Usage")]
    public async Task InvalidLaterGroup_RejectsEveryWrite(string options, string diagnostic)
    {
        var output = await TestCli.Run(_root,
            ["create-classes", "Generated", "Sample", "Item", "--next", .. options.Split(' '), "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
    }

    [TestCase("Models/Catalog.cs")]
    [TestCase("Models/Catalog.cs/keep.txt")]
    [TestCase("Models")]
    public async Task OccupiedPath_PreservesDestinationAndEarlierGroup(string existing)
    {
        var path = Path.Combine(_root, existing);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "Keep this file");

        await TestCli.Run(_root,
            ["create-classes", "Generated", "Sample", "Item", "--next", "Models", "Sample", "Catalog", "--apply"], 1);

        Assert.That(File.ReadAllText(path), Is.EqualTo("Keep this file"));
        Assert.That(Directory.Exists(Path.Combine(_root, "Generated")), Is.False);
    }

    [TestCase(@"\\?\", "")]
    [TestCase(@"\\.\", "")]
    [TestCase(@"\??\", "")]
    [TestCase(@"\\?\", ".")]
    [TestCase(@"\\?\", " ")]
    [Platform("Win")]
    public async Task DevicePaths_CannotBypassConflictsOrPathChecks(string prefix, string suffix)
    {
        var directory = Path.Combine(_root, "Generated");
        var alternate = prefix + directory + suffix;
        var error = await TestCli.Run(_root,
            ["create-classes", directory, "Sample", "Item", "--next", alternate, "Sample", "Item", "--apply"], 1);

        var expected = suffix.Length == 0 ? "affected by multiple steps" : "without trailing dots or spaces";
        Assert.That(error, Does.Contain(expected));
        Assert.That(Directory.Exists(directory), Is.False);
        Assert.That(Directory.Exists(alternate), Is.False);
    }

    [TestCase(220, 0)]
    [TestCase(260, 1)]
    public async Task ClassFilenameLimit_CheckedBeforeWriting(int length, int exitCode)
    {
        var name = new string('A', length);
        var output = await TestCli.Run(_root, ["create-classes", "Models", "App", name, "--apply"], exitCode);
        if (exitCode != 0)
        {
            Assert.That(output, Does.Contain("class filename limit"));
            Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
            return;
        }

        var path = Path.Combine(_root, "Models", name + ".cs");
        Assert.That(File.ReadAllText(path), Does.Contain($"public class {name}"));
    }

    [Test]
    [Platform("Win")]
    public async Task OverlongDirectory_RejectsEveryWrite()
    {
        var directory = new string('A', 260);
        var output = await TestCli.Run(_root,
            ["create-classes", "Valid", "App", "Job", "--next", directory, "Sample", "Item", "--apply"], 1);
        Assert.That(output, Does.Contain("Windows directory-name limit"));
        Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
    }

    [TestCase("create-classes Models Sample Item")]
    [TestCase("create-classes Models Sample Item --next --apply")]
    [TestCase("create-classes --apply Sample Item --preview")]
    public async Task IncompleteGroup_DoesNotWrite(string command)
    {
        var error = await TestCli.Run(_root, command.Split(' ').ToList(), 1);
        Assert.That(error, Does.Contain("Usage"));
        Assert.That(Directory.GetFileSystemEntries(_root), Is.Empty);
    }
}
