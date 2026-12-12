using NUnit.Framework;

namespace EditBear.Tests.Batch;

[TestFixture]
public class BatchCliTests
{
    private const string OrderSource = "namespace Sample;\n\npublic enum OrderStatus { New }\n\npublic enum OrderPriority { Standard }\n";
    private const string InvoiceSource = "namespace Sample;\n\npublic enum InvoiceStatus { Unpaid }\n";
    private const string Batch = """
        steps:
          - extract-enums:
              from: Orders/Order.cs
              names: [OrderStatus, OrderPriority]
          - extract-enums:
              names: [InvoiceStatus] # Field order can vary
              from: 'Billing Files/Invoice.cs'
        """;
    private const string MixedBatch = """
        steps:
          - create-classes:
              namespace: Sample.Services
              names: [OrderService, ReceiptService]
              directory: 'Generated Files/Services' # Resolved from the batch file
              modifier: sealed
              accessibility: internal
          - extract-enums:
              from: Orders/Order.cs
              names: [OrderStatus]
          - create-classes:
              directory: 'Generated Files'
              namespace: Sample
              names: [Catalog]
        """;

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-batch-").FullName;
        Directory.CreateDirectory(Path.Combine(_directory, "Orders"));
        Directory.CreateDirectory(Path.Combine(_directory, "Billing Files"));
        File.WriteAllText(Path.Combine(_directory, "Orders", "Order.cs"), OrderSource);
        File.WriteAllText(Path.Combine(_directory, "Billing Files", "Invoice.cs"), InvoiceSource);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Batch_WithTwoSources_ReportsTheFilesAndWritesOnlyInApplyMode(string mode, bool writes)
    {
        var output = await RunBatch(Batch, mode, expectedExitCode: 0);

        var changedPaths = new List<string>
        {
            Path.Combine("Orders", "Order.cs"),
            Path.Combine("Orders", "Types", "OrderStatus.cs"),
            Path.Combine("Orders", "Types", "OrderPriority.cs"),
            Path.Combine("Billing Files", "Invoice.cs"),
            Path.Combine("Billing Files", "Types", "InvoiceStatus.cs"),
        };

        var label = writes ? "Changed" : "Would change";
        var expectedLines = changedPaths.Select(path => $"{label} {path}").ToList();
        if (writes)
        {
            expectedLines.Add("Verified 5 written files against the plan.");
        }

        var outputLines = output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').ToList();
        Assert.That(outputLines, Is.EqualTo(expectedLines));

        if (!writes)
        {
            AssertWorkspaceUnchanged();
            return;
        }

        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[0])), Does.Not.Contain("enum OrderStatus"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[1])), Does.Contain("enum OrderStatus"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[0])), Does.Not.Contain("enum OrderPriority"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[2])), Does.Contain("enum OrderPriority"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[3])), Does.Not.Contain("enum InvoiceStatus"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, changedPaths[4])), Does.Contain("enum InvoiceStatus"));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Batch_WithMixedSteps_ReportsFilesInOrderAndScaffoldsClassesInApplyMode(string mode, bool writes)
    {
        var output = await RunBatch(MixedBatch, mode, expectedExitCode: 0);
        var orderServicePath = Path.Combine("Generated Files", "Services", "OrderService.cs");
        var receiptServicePath = Path.Combine("Generated Files", "Services", "ReceiptService.cs");
        var catalogPath = Path.Combine("Generated Files", "Catalog.cs");
        var changedPaths = new List<string>
        {
            orderServicePath,
            receiptServicePath,
            Path.Combine("Orders", "Order.cs"),
            Path.Combine("Orders", "Types", "OrderStatus.cs"),
            catalogPath,
        };
        var label = writes ? "Changed" : "Would change";
        var outputLines = output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').ToList();
        var expected = changedPaths.Select(path => $"{label} {path}").ToList();
        if (writes)
        {
            expected.Add("Verified 5 written files against the plan.");
        }

        Assert.That(outputLines, Is.EqualTo(expected));

        if (!writes)
        {
            Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files")), Is.False);
            AssertWorkspaceUnchanged();
            return;
        }

        var orderService = File.ReadAllText(Path.Combine(_directory, orderServicePath));
        var receiptService = File.ReadAllText(Path.Combine(_directory, receiptServicePath));
        var catalog = File.ReadAllText(Path.Combine(_directory, catalogPath));
        Assert.That(orderService, Is.EqualTo("namespace Sample.Services;\n\ninternal sealed class OrderService\n{\n}\n"));
        Assert.That(receiptService, Is.EqualTo("namespace Sample.Services;\n\ninternal sealed class ReceiptService\n{\n}\n"));
        Assert.That(catalog, Is.EqualTo("namespace Sample;\n\npublic class Catalog\n{\n}\n"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Orders", "Order.cs")), Does.Not.Contain("enum OrderStatus"));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Orders", "Types", "OrderStatus.cs")), Does.Contain("enum OrderStatus"));
    }

    [TestCase("namespace: Sample\n", "namespace: Sample.class\n", "not a supported C# namespace")]
    [TestCase("namespace: Sample\n", "namespace: 1Sample\n", "not a supported C# namespace")]
    [TestCase("names: [Catalog]", "names: [catalog]", "Invalid class name")]
    [TestCase("names: [Catalog]", "names: [Catalog, CATALOG]", "Multiple class names map to")]
    [TestCase("names: [Catalog]", "names: [Catalog]\n      modifier: partial", "'modifier' must be")]
    [TestCase("names: [Catalog]", "names: [Catalog]\n      accessibility: private", "'accessibility' must be")]
    [TestCase("names: [Catalog]", "from: Catalog.cs", "expected 'directory:")]
    [TestCase("names: [Catalog]", "", "needs 'directory', 'namespace', and 'names'")]
    public async Task Apply_WithInvalidLaterClassStep_LeavesEarlierStepsUntouched(
        string original,
        string replacement,
        string diagnostic)
    {
        var invalidBatch = MixedBatch.ReplaceLineEndings("\n").Replace(original, replacement);
        var output = await RunBatch(invalidBatch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Apply_WithOccupiedClassDestination_LeavesEarlierStepsAndDestinationUntouched(bool isDirectory)
    {
        var classPath = Path.Combine(_directory, "Generated Files", "Catalog.cs");
        var existingPath = classPath;
        if (isDirectory)
        {
            existingPath = Path.Combine(classPath, "keep.txt");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(existingPath)!);
        const string existingContent = "Keep this file";
        File.WriteAllText(existingPath, existingContent);

        var output = await RunBatch(MixedBatch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("already exists"));
        Assert.That(File.ReadAllText(existingPath), Is.EqualTo(existingContent));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files", "Services")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [TestCase("Orders/Types", "OrderStatus")]
    [TestCase("Orders/./Types", "OrderStatus")]
    [TestCase("Orders/Types/OrderStatus.cs", "NestedClass")]
    [TestCase("'Generated Files/Services'", "OrderService")]
    public async Task Apply_WithOverlappingClassAndBatchPaths_RejectsEveryWrite(string directory, string className)
    {
        var overlapping = MixedBatch.ReplaceLineEndings("\n")
            .Replace("directory: 'Generated Files'\n", $"directory: {directory}\n")
            .Replace("names: [Catalog]", $"names: [{className}]");

        var output = await RunBatch(overlapping, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("affected by multiple steps"));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [Test]
    public async Task Apply_WithFileInOutputDirectoryPath_RejectsEveryWrite()
    {
        var blocked = MixedBatch.ReplaceLineEndings("\n")
            .Replace("directory: 'Generated Files'\n", "directory: Orders/Order.cs/Nested\n");

        var output = await RunBatch(blocked, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("must be a folder"));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [TestCase(@"\\?\")]
    [TestCase(@"\\.\")]
    [TestCase(@"\??\")]
    public async Task Apply_WithEquivalentWindowsDevicePaths_RejectsEveryWrite(string prefix)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows device paths are only supported on Windows.");
        }

        var directory = Path.Combine(_directory, "Generated");
        var overlapping = $$"""
            steps:
              - create-classes:
                  directory: '{{directory}}'
                  namespace: Sample
                  names: [Catalog]
              - create-classes:
                  directory: '{{prefix}}{{directory}}'
                  namespace: Sample
                  names: [Catalog]
            """;

        var output = await RunBatch(overlapping, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("affected by multiple steps"));
        Assert.That(Directory.Exists(directory), Is.False);
    }

    [TestCase(".")]
    [TestCase(" ")]
    public async Task Apply_WithVerbatimOnlyWindowsDirectory_ReportsUnsupportedPathBeforeWriting(string suffix)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows device paths are only supported on Windows.");
        }

        var directory = Path.Combine(_directory, "Generated");
        var verbatimDirectory = @"\\?\" + directory + suffix;
        var batch = $$"""
            steps:
              - create-classes:
                  directory: '{{directory}}'
                  namespace: Sample
                  names: [Catalog]
              - create-classes:
                  directory: '{{verbatimDirectory}}'
                  namespace: Sample
                  names: [Catalog]
            """;

        var output = await RunBatch(batch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("without trailing dots or spaces"));
        Assert.That(Directory.Exists(directory), Is.False);
        Assert.That(Directory.Exists(verbatimDirectory), Is.False);
    }

    [TestCase(false, "affected by multiple steps")]
    [TestCase(true, "left a recovery copy")]
    public async Task Apply_WithOccupiedOrPlannedEnumRecoveryPath_RejectsEveryWrite(bool directoryExists, string diagnostic)
    {
        const string batch = """
            steps:
              - create-classes:
                  directory: Orders/Order.cs.editbear-backup
                  namespace: Sample
                  names: [Catalog]
              - extract-enums:
                  from: Orders/Order.cs
                  names: [OrderStatus]
            """;
        var backupPath = Path.Combine(_directory, "Orders", "Order.cs.editbear-backup");
        if (directoryExists)
        {
            Directory.CreateDirectory(backupPath);
        }

        var output = await RunBatch(batch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(Directory.Exists(backupPath), Is.EqualTo(directoryExists));
        Assert.That(File.Exists(Path.Combine(backupPath, "Catalog.cs")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [Test]
    public async Task Apply_WithLongValidClassFileName_WritesTheClass()
    {
        var name = new string('A', 220);
        var batch = $$"""
            steps:
              - create-classes:
                  directory: Generated
                  namespace: Sample
                  names: [{{name}}]
            """;

        var preview = await RunBatch(batch, "--preview", expectedExitCode: 0);
        var destination = Path.Combine("Generated", name + ".cs");
        Assert.That(preview.TrimEnd(), Is.EqualTo($"Would change {destination}"));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated")), Is.False);

        var applied = await RunBatch(batch, "--apply", expectedExitCode: 0);
        Assert.That(applied.TrimEnd().ReplaceLineEndings("\n"), Is.EqualTo($"Changed {destination}\nVerified 1 written file against the plan."));
        Assert.That(File.ReadAllText(Path.Combine(_directory, destination)), Does.Contain($"public class {name}"));
    }

    [TestCase(false, "class filename limit")]
    [TestCase(true, "Windows directory-name limit")]
    public async Task Apply_WithOverlongPathComponent_RejectsEveryWrite(bool useDirectory, string diagnostic)
    {
        if (useDirectory && !OperatingSystem.IsWindows())
        {
            Assert.Ignore("This directory-name limit is specific to Windows.");
        }

        var overlong = new string('A', 260);
        var batch = MixedBatch.Replace("names: [Catalog]", $"names: [{overlong}]");
        if (useDirectory)
        {
            batch = MixedBatch.ReplaceLineEndings("\n")
                .Replace("directory: 'Generated Files'\n", $"directory: 'Generated Files/{overlong}'\n");
        }

        var output = await RunBatch(batch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Generated Files")), Is.False);
        AssertWorkspaceUnchanged();
    }

    [TestCase("names: []", "expected 'from:")]
    [TestCase("unknown: [InvoiceStatus]", "expected 'from:")]
    [TestCase("names: [Missing]", "Missing")]
    public async Task Apply_WithInvalidLaterStep_LeavesTheWorkspaceUnchanged(string field, string diagnostic)
    {
        var invalidBatch = Batch.Replace("names: [InvoiceStatus]", field);
        var output = await RunBatch(invalidBatch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain(diagnostic));
        AssertWorkspaceUnchanged();
    }

    [Test]
    public async Task Apply_WithOverlappingSources_LeavesTheWorkspaceUnchanged()
    {
        const string overlapping = """
            steps:
              - extract-enums:
                  from: Orders/Order.cs
                  names: [OrderStatus]
              - extract-enums:
                  from: Orders/./Order.cs
                  names: [OrderStatus]
            """;

        var output = await RunBatch(overlapping, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain("affected by multiple steps"));
        AssertWorkspaceUnchanged();
    }

    [Test]
    public async Task Batch_WithoutMode_RequiresAnExplicitChoice()
    {
        var output = await RunBatch(Batch, string.Empty, expectedExitCode: 1);

        Assert.That(output, Does.Contain("--preview|--apply"));
        AssertWorkspaceUnchanged();
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypesCommand_PreservesCodeAndOnlyWritesInApplyMode(string mode, bool writes)
    {
        const string header = "global using System;\nusing Text = System.String;\n[assembly: CLSCompliant(true)]\nnamespace Sample;\nusing Count = System.Int32;\n\n";
        const string movedClass = "/// <summary>A sample type.</summary>\n[Obsolete]\npublic class Moved<T> where T : class\n{\n    public Text Display(Count n) => $$\"\"\"{ {{n}} }\"\"\";\n}\n";
        const string movedRecord = "public sealed record Value(Count Number); // Keep this comment\n";
        const string remaining = "public class Remains { public class Nested { } }\n";
        var source = header + movedClass + "\n" + remaining + "\n" + movedRecord;
        var sourcePath = Path.Combine(_directory, "Orders", "Bundle.cs");
        var classPath = Path.Combine(_directory, "Orders", "Moved.cs");
        var recordPath = Path.Combine(_directory, "Orders", "Value.cs");
        var encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        File.WriteAllText(sourcePath, source.ReplaceLineEndings("\r\n"), encoding);

        var output = await TestCli.Run(_directory, ["extract-types", Path.Combine("Orders", "Bundle.cs"), "Moved", "Value", mode], 0);

        var label = writes ? "Changed" : "Would change";
        var expected = new List<string>
        {
            $"{label} {Path.Combine("Orders", "Bundle.cs")}",
            $"{label} {Path.Combine("Orders", "Moved.cs")}",
            $"{label} {Path.Combine("Orders", "Value.cs")}",
        };
        if (writes)
        {
            expected.Add("Verified 3 written files against the plan.");
        }

        Assert.That(output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'), Is.EqualTo(expected));
        if (!writes)
        {
            Assert.That(File.ReadAllText(sourcePath), Is.EqualTo(source.ReplaceLineEndings("\r\n")));
            Assert.That(File.Exists(classPath), Is.False);
            Assert.That(File.Exists(recordPath), Is.False);
            return;
        }

        const string copiedHeader = "using Text = System.String;\nnamespace Sample;\nusing Count = System.Int32;\n\n";
        Assert.That(File.ReadAllText(classPath), Is.EqualTo((copiedHeader + movedClass).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllText(recordPath), Is.EqualTo((copiedHeader + movedRecord).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo((header + remaining).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllBytes(classPath).AsSpan().StartsWith(encoding.Preamble), Is.True);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypes_WithMultipleSources_ReportsChangesInArgumentOrder(string mode, bool writes)
    {
        var first = Path.Combine("Orders", "One.cs");
        var second = Path.Combine("Billing Files", "Two.cs");
        var third = Path.Combine("Orders", "Three.cs");
        const string header = "namespace Sample;\n";
        const string firstSource = header + "\npublic class A { }\n\npublic record B();\n";
        const string secondSource = header + "\npublic record C();\n";
        const string thirdSource = header + "\npublic class D { }\n";
        File.WriteAllText(Path.Combine(_directory, first), firstSource);
        File.WriteAllText(Path.Combine(_directory, second), secondSource);
        File.WriteAllText(Path.Combine(_directory, third), thirdSource);

        var output = await TestCli.Run(_directory, ["extract-types", first, "A", "B", second, "C", third, "D", mode], 0);

        var label = writes ? "Changed" : "Would change";
        var paths = new List<string>
        {
            first, Path.Combine("Orders", "A.cs"), Path.Combine("Orders", "B.cs"),
            second, Path.Combine("Billing Files", "C.cs"),
            third, Path.Combine("Orders", "D.cs"),
        };
        var expected = paths.Select(path => $"{label} {path}").ToList();
        if (writes)
        {
            expected.Add("Verified 7 written files against the plan.");
        }

        Assert.That(output.TrimEnd().ReplaceLineEndings("\n").Split('\n'), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(Path.Combine(_directory, first)), Is.EqualTo(writes ? header : firstSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, second)), Is.EqualTo(writes ? header : secondSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, third)), Is.EqualTo(writes ? header : thirdSource));
        foreach (var path in paths)
        {
            var isSource = path == first || path == second || path == third;
            Assert.That(File.Exists(Path.Combine(_directory, path)), Is.EqualTo(isSource || writes), path);
        }
    }

    [TestCase("Missing", "Missing")]
    [TestCase("Moved", "affected by multiple steps")]
    [TestCase("", "at least one type")]
    public async Task ExtractTypes_WithInvalidLaterSource_RejectsEveryWrite(string name, string diagnostic)
    {
        const string source = "namespace Sample;\n\npublic class Moved { }\n";
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, "Second.cs");
        File.WriteAllText(first, source);
        File.WriteAllText(second, source);
        var arguments = new List<string> { "extract-types", first, "Moved", second };
        if (name.Length > 0)
        {
            arguments.Add(name);
        }

        arguments.Add("--apply");
        var output = await TestCli.Run(_directory, arguments, 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(File.ReadAllText(first), Is.EqualTo(source));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Moved.cs")), Is.False);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypes_All_KeepsMatchingAndUnrelatedDeclarations(string mode, bool writes)
    {
        const string header = "namespace Sample;\n";
        const string kept = header + "\npublic class Host { public class Nested { } }\n\npublic enum Status { New }\n";
        const string moved = "\npublic record struct Value(int Number);\n";
        const string other = header + "\npublic class Other { }\n";
        var host = Path.Combine(_directory, "Host.cs");
        var bundle = Path.Combine(_directory, "Bundle.cs");
        File.WriteAllText(host, kept + moved);
        File.WriteAllText(bundle, other);

        var output = await TestCli.Run(_directory, ["extract-types", "--all", host, bundle, mode], 0);

        Assert.That(output, Does.Contain("Value.cs").And.Contain("Other.cs"));
        Assert.That(File.ReadAllText(host), Is.EqualTo(writes ? kept : kept + moved));
        Assert.That(File.ReadAllText(bundle), Is.EqualTo(writes ? header : other));
        if (writes)
        {
            Assert.That(File.ReadAllText(Path.Combine(_directory, "Value.cs")), Is.EqualTo(header + moved));
            Assert.That(File.ReadAllText(Path.Combine(_directory, "Other.cs")), Is.EqualTo(other));
            return;
        }

        Assert.That(File.Exists(Path.Combine(_directory, "Value.cs")), Is.False);
        Assert.That(File.Exists(Path.Combine(_directory, "Other.cs")), Is.False);
    }

    [TestCase("class CON { }", "supported type file name")]
    [TestCase("class Item { } class ITEM { }", "duplicate destination")]
    [TestCase("partial class Item { }", "partial")]
    [TestCase("class Host { }", "No top-level")]
    public async Task ExtractTypes_All_ValidatesDiscoveredNamesBeforeWriting(string declaration, string diagnostic)
    {
        var source = $"namespace Sample;\n\n{declaration}\n";
        var path = Path.Combine(_directory, "Host.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["extract-types", "--all", path, "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new List<string> { path }));
    }

    [TestCase("public partial class Moved { }", "partial")]
    [TestCase("public class Host { public class Moved { } }", "top-level")]
    [TestCase("public class Moved { } public class Moved<T> { }", "ambiguous")]
    [TestCase("public struct Moved { } public class Moved<T> { }", "ambiguous")]
    [TestCase("public class Moved { unclosed", "syntax")]
    [TestCase("file class Helper { } public class Moved { }", "file-local")]
    [TestCase("#nullable enable\npublic class Moved { }", "preprocessor")]
    public async Task Batch_WithUnsupportedTypeExtraction_LeavesEarlierStepsUntouched(string declaration, string diagnostic)
    {
        const string batch = """
            steps:
              - extract-enums:
                  from: Orders/Order.cs
                  names: [OrderStatus]
              - extract-types:
                  from: 'Billing Files/Bundle.cs'
                  names: [Moved]
            """;
        var sourcePath = Path.Combine(_directory, "Billing Files", "Bundle.cs");
        var source = "namespace Sample;\n\n" + declaration + "\n";
        File.WriteAllText(sourcePath, source);

        var output = await RunBatch(batch, "--apply", expectedExitCode: 1);

        Assert.That(output, Does.Contain(diagnostic).IgnoreCase);
        AssertWorkspaceUnchanged();
        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Billing Files", "Moved.cs")), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Batch_ComposesTypeExtractionWithClassCreationAndRejectsOverlaps(bool overlaps)
    {
        var className = overlaps ? "Moved" : "Generated";
        var batch = $$"""
            steps:
              - create-classes:
                  directory: 'Billing Files'
                  names: [{{className}}]
                  namespace: Sample
              - extract-types:
                  from: 'Billing Files/Bundle.cs'
                  names: [Moved]
            """;
        var sourcePath = Path.Combine(_directory, "Billing Files", "Bundle.cs");
        var movedPath = Path.Combine(_directory, "Billing Files", "Moved.cs");
        const string source = "namespace Sample;\n\npublic class Moved { }\n";
        File.WriteAllText(sourcePath, source);

        var output = await RunBatch(batch, "--apply", expectedExitCode: overlaps ? 1 : 0);

        if (overlaps)
        {
            Assert.That(output, Does.Contain("affected by multiple steps"));
            Assert.That(File.ReadAllText(sourcePath), Is.EqualTo(source));
            Assert.That(File.Exists(movedPath), Is.False);
            return;
        }

        Assert.That(File.ReadAllText(movedPath), Is.EqualTo(source));
        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo("namespace Sample;\n"));
        Assert.That(File.Exists(Path.Combine(_directory, "Billing Files", "Generated.cs")), Is.True);
    }

    [Test]
    public async Task ExtractTypesCommand_WithLongFileNames_MovesTheTypeAndCleansUp()
    {
        var sourceName = new string('A', 243) + ".cs";
        var typeName = new string('B', 243);
        var sourcePath = Path.Combine(_directory, "Orders", sourceName);
        var outputPath = Path.Combine(_directory, "Orders", typeName + ".cs");
        var source = $"namespace Sample;\n\npublic class {typeName} {{ }}\n";
        File.WriteAllText(sourcePath, source);

        await TestCli.Run(_directory, ["extract-types", Path.Combine("Orders", sourceName), typeName, "--apply"], 0);

        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo("namespace Sample;\n"));
        Assert.That(File.ReadAllText(outputPath), Is.EqualTo(source));
        Assert.That(Directory.EnumerateFiles(Path.Combine(_directory, "Orders"), ".editbear-*"), Is.Empty);
    }

    [Test]
    public async Task InteractiveBatch_PreviewsBeforeApplyAndReusesTheSession()
    {
        var source = Path.Combine(_directory, "Models.cs");
        var moved = Path.Combine(_directory, "Line.cs");
        const string contents = "namespace Sample;\n\npublic class Line { }\n\npublic record Total();\n";
        File.WriteAllText(source, contents);
        using var process = TestCli.Start(_directory, ["batch", "--interactive"]);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var input = process.StandardInput;
        var output = process.StandardOutput;

        await input.WriteLineAsync("steps:\n  - extract-types:\n      from: Models.cs");
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Types: Line, Total"));
        await input.WriteLineAsync("      names: [Line]");
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Step ready: 2 file(s)"));
        Assert.That(File.ReadAllText(source), Is.EqualTo(contents));
        Assert.That(File.Exists(moved), Is.False);

        await input.WriteLineAsync(":apply");
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Changed Models.cs"));
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Changed Line.cs"));
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Verified 2 written files against the plan."));
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Applied"));
        Assert.That(File.ReadAllText(moved), Is.EqualTo("namespace Sample;\n\npublic class Line { }\n"));

        await input.WriteLineAsync("steps:\n  - extract-types:\n      from: Models.cs");
        Assert.That(await output.ReadLineAsync(timeout.Token), Is.EqualTo("Types: Total"));
        input.Close();
        await process.WaitForExitAsync(timeout.Token);
        Assert.That(process.ExitCode, Is.Zero);
        Assert.That(File.ReadAllText(source), Is.EqualTo("namespace Sample;\n\npublic record Total();\n"));
    }

    [TestCase("", 0, "Step ready")]
    [TestCase(":reset", 0, "Reset")]
    [TestCase("  - extract-types:\n      from: Models.cs\n:apply", 1, "needs 'from' and 'names'")]
    [TestCase("  - extract-enums:\n      from: Orders/Order.cs\n      names: [OrderPriority]\n:apply", 1, "affected by multiple steps")]
    [TestCase("  - create-classes:\n      names: [Missing]\n:apply", 1, "needs")]
    [TestCase("      typo: [OrderStatus]\n:apply", 1, "expected")]
    public async Task InteractiveBatch_DiscardsUnappliedOrInvalidSteps(string ending, int exitCode, string diagnostic)
    {
        var yaml = "steps:\n  - extract-enums:\n      from: Orders/Order.cs\n      names: [OrderStatus]\n";
        var output = await TestCli.Run(_directory, ["batch", "--interactive"], exitCode, yaml + ending);

        Assert.That(output, Does.Contain(diagnostic));
        AssertWorkspaceUnchanged();
    }

    [TestCase("replace: 'NewValue'", "    NewValue\n")]
    [TestCase("replace: ''", "    \n")]
    [TestCase("before: 'First()'", "    First()\n    ' old # note\n")]
    [TestCase("after: 'Last()'", "    ' old # note\n    Last()\n")]
    public async Task Batch_Edit_UsesLiteralTextRelativeToTheYamlFile(string operation, string expected)
    {
        var source = Path.Combine(_directory, "Billing Files", "Notes.vb");
        File.WriteAllText(source, "    ' old # note\n");
        var batch = $$"""
            steps:
              - edit:
                  from: 'Billing Files/Notes.vb'
                  find: ''' old # note'
                  {{operation}}
            """;

        await RunBatch(batch, "--apply", 0);

        Assert.That(File.ReadAllText(source), Is.EqualTo(expected));
    }

    [Test]
    public async Task InteractiveEdit_ConflictingExtractionBlocksAllWrites()
    {
        const string input = """
            steps:
              - edit:
                  from: Orders/Order.cs
                  find: 'Standard'
                  replace: 'Normal'
              - extract-enums:
                  from: Orders/Order.cs
                  names: [OrderStatus]
            :apply
            """;

        var output = await TestCli.Run(_directory, ["batch", "--interactive"], 1, input);

        Assert.That(output, Does.Contain("Step ready").And.Contain("affected by multiple steps"));
        AssertWorkspaceUnchanged();
    }

    private async Task<string> RunBatch(string batch, string mode, int expectedExitCode)
    {
        var batchPath = Path.Combine(_directory, "edits.yaml");
        File.WriteAllText(batchPath, batch);

        var arguments = new List<string> { "batch", batchPath };
        if (mode.Length > 0)
        {
            arguments.Add(mode);
        }

        return await TestCli.Run(Path.GetDirectoryName(_directory)!, arguments, expectedExitCode);
    }

    private void AssertWorkspaceUnchanged()
    {
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Orders", "Order.cs")), Is.EqualTo(OrderSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Billing Files", "Invoice.cs")), Is.EqualTo(InvoiceSource));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Orders", "Types")), Is.False);
        Assert.That(Directory.Exists(Path.Combine(_directory, "Billing Files", "Types")), Is.False);
    }
}
