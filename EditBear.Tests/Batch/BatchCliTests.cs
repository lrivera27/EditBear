using System.Diagnostics;
using EditBear.ExtractEnums;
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

    private async Task<string> RunBatch(string batch, string mode, int expectedExitCode)
    {
        var batchPath = Path.Combine(_directory, "edits.yaml");
        File.WriteAllText(batchPath, batch);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(_directory)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        start.ArgumentList.Add(typeof(ExtractEnumsUseCase).Assembly.Location);
        start.ArgumentList.Add("batch");
        start.ArgumentList.Add(batchPath);
        if (mode.Length > 0)
        {
            start.ArgumentList.Add(mode);
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await process.WaitForExitAsync(timeout.Token);

        var output = await stdout;
        var error = await stderr;
        Assert.That(process.ExitCode, Is.EqualTo(expectedExitCode), error);
        return output + error;
    }

    private void AssertWorkspaceUnchanged()
    {
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Orders", "Order.cs")), Is.EqualTo(OrderSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, "Billing Files", "Invoice.cs")), Is.EqualTo(InvoiceSource));
        Assert.That(Directory.Exists(Path.Combine(_directory, "Orders", "Types")), Is.False);
        Assert.That(Directory.Exists(Path.Combine(_directory, "Billing Files", "Types")), Is.False);
    }
}
