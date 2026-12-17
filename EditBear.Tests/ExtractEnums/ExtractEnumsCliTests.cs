using NUnit.Framework;

namespace EditBear.Tests.ExtractEnums;

[TestFixture]
public class ExtractEnumsCliTests
{
    private const string Orders = "namespace Sample;\n\npublic enum Status { New }\n\npublic enum Priority { Standard }\n";
    private const string Invoice = "namespace Sample;\n\npublic enum Payment { Unpaid }\n";
    private string _root = string.Empty;
    private string _orders = string.Empty;
    private string _invoice = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-enum-cli-").FullName;
        _orders = Path.Combine(_root, "Order.cs");
        _invoice = Path.Combine(_root, "Billing Files", "Invoice.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(_invoice)!);
        File.WriteAllText(_orders, Orders);
        File.WriteAllText(_invoice, Invoice);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task MultipleSources_ReportInOrderAndWriteOnlyOnApply(string mode, bool write)
    {
        var output = await TestCli.Run(_root,
            ["extract-enums", "Order.cs", "Status", "Priority", _invoice, "Payment", mode], 0);
        var label = write ? "Changed" : "Would change";
        var expected = new List<string>
        {
            $"{label} Order.cs",
            $"{label} {Path.Combine("Types", "Status.cs")}",
            $"{label} {Path.Combine("Types", "Priority.cs")}",
            $"{label} {Path.Combine("Billing Files", "Invoice.cs")}",
            $"{label} {Path.Combine("Billing Files", "Types", "Payment.cs")}",
        };
        if (write)
        {
            expected.Add("Verified 5 written files against the plan.");
        }

        Assert.That(output.TrimEnd().ReplaceLineEndings("\n").Split('\n'), Is.EqualTo(expected));
        if (!write)
        {
            AssertUnchanged();
            return;
        }

        Assert.That(File.ReadAllText(_orders), Does.Not.Contain("enum"));
        Assert.That(File.ReadAllText(_invoice), Does.Not.Contain("enum"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Types", "Status.cs")), Does.Contain("enum Status"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Types", "Priority.cs")), Does.Contain("enum Priority"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Billing Files", "Types", "Payment.cs")), Does.Contain("enum Payment"));
    }

    [TestCase("./Order.cs", "Status", "affected by multiple steps")]
    [TestCase("Billing Files/Invoice.cs", "Missing", "Missing")]
    [TestCase("Billing Files/Invoice.cs", "", "at least one enum")]
    public async Task LaterConflictOrInvalidName_LeavesAllFilesIntact(string file, string name, string diagnostic)
    {
        var arguments = new List<string> { "extract-enums", "Order.cs", "Status", file };
        if (name.Length > 0)
        {
            arguments.Add(name);
        }

        arguments.Add("--apply");
        var output = await TestCli.Run(_root, arguments, 1);
        Assert.That(output, Does.Contain(diagnostic));
        AssertUnchanged();
    }

    [Test]
    public async Task MultipleSources_RequireExplicitMode()
    {
        var output = await TestCli.Run(_root, ["extract-enums", "Order.cs", "Status", _invoice, "Payment"], 1);
        Assert.That(output, Does.Contain("--preview|--apply"));
        AssertUnchanged();
    }

    [Test]
    public async Task Summary_ReportsOneVerifiedTotalForAllSources()
    {
        var output = await TestCli.Run(_root,
            ["--summary", "extract-enums", "Order.cs", "Status", "Priority", _invoice, "Payment", "--apply"], 0);
        Assert.That(output, Does.Contain("extracted 3 enums. Verified 5 files"));
        Assert.That(output.Split("🐻"), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task Preview_WithoutNamesNeverWrites()
    {
        await TestCli.Run(_root, ["extract-enums", "Order.cs", "--preview"], 1);
        AssertUnchanged();
    }

    [Test]
    public async Task SingleSource_WithoutModeWritesAndReportsOnlyDestinationAndVerification()
    {
        var output = await TestCli.Run(_root, ["extract-enums", "Order.cs", "Status"], 0);

        var destination = Path.Combine(_root, "Types", "Status.cs");
        Assert.That(File.ReadAllText(destination), Does.Contain("enum Status"));
        Assert.That(File.ReadAllText(_orders), Does.Contain("enum Priority").And.Not.Contain("enum Status"));
        Assert.That(output.TrimEnd().ReplaceLineEndings("\n"), Is.EqualTo($"{destination}\nVerified 2 written files against the plan."));
    }

    private void AssertUnchanged()
    {
        Assert.That(File.ReadAllText(_orders), Is.EqualTo(Orders));
        Assert.That(File.ReadAllText(_invoice), Is.EqualTo(Invoice));
        Assert.That(Directory.Exists(Path.Combine(_root, "Types")), Is.False);
        Assert.That(Directory.Exists(Path.Combine(_root, "Billing Files", "Types")), Is.False);
    }
}
