using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Reporting;

[TestFixture]
public class BatchReportCliTests
{
    private const string First = "// Before\r\nclass A {}\r\n";
    private const string Second = "class B { int Value => 1; }";
    private string _root = string.Empty;
    private string _first = string.Empty;
    private string _second = string.Empty;
    private string _folder = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-report-").FullName;
        _folder = Directory.CreateDirectory(Path.Combine(_root, "Other")).FullName;
        _first = Path.Combine(_root, "A.cs");
        _second = Path.Combine(_folder, "B.cs");
        File.WriteAllText(_first, First);
        File.WriteAllText(_second, Second);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task MissingMatch_ReportsTheFailingGroupWithoutClaimingEarlierWork(string mode)
    {
        var before = File.ReadAllBytes(_first);
        var other = File.ReadAllBytes(_second);
        var output = await TestCli.Run(_root, ["--summary", "edit", "A.cs", "--replace-comment", "Before", "After",
            "--next", "Other/B.cs", "--replace", "missing", "2", mode], 1);

        var expected = $"'{_second}': Group 2. Change 1 found no exact match.\nNo groups applied.\n";
        Assert.That(output, Is.EqualTo(expected.ReplaceLineEndings()));
        Assert.That(File.ReadAllBytes(_first), Is.EqualTo(before));
        Assert.That(File.ReadAllBytes(_second), Is.EqualTo(other));
    }

    [Test]
    public async Task Details_VerifyOncePerFileInFirstRequestOrderAcrossWorktrees()
    {
        File.WriteAllText(Path.Combine(_root, ".git"), "gitdir: ../repo/.git/worktrees/client");
        File.WriteAllText(Path.Combine(_folder, ".git"), "gitdir: ../repo/.git/worktrees/other");
        File.WriteAllText(Path.Combine(_root, "Client.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(_folder, "Other.csproj"), "<Project/>");
        var args = new List<string>
        {
            "edit", "--check", "--check-format", "--details", "Other/B.cs", "--replace", "1", "2",
            "--next", "A.cs", "--replace-comment", "Before", "After", "--next", "Other/B.cs", "--replace", "2", "3",
        };

        var expected = "Checked changed XML doc gaps and C# block spacing.\n"
            + "Verified Other/B.cs (2 changes from groups 1, 3)\nVerified A.cs (1 change from group 2)\n";
        var preview = await TestCli.Run(_root, [.. args, "--preview"], 0);
        Assert.That(preview.Replace('\\', '/'), Is.EqualTo(expected.Replace("Verified", "Would change").ReplaceLineEndings()));
        Assert.That(File.ReadAllText(_first), Is.EqualTo(First));
        Assert.That(File.ReadAllText(_second), Is.EqualTo(Second));

        var output = await TestCli.Run(_root, [.. args, "--apply"], 0);
        Assert.That(output.Replace('\\', '/'), Is.EqualTo(expected.ReplaceLineEndings()));
        Assert.That(File.ReadAllText(_first), Is.EqualTo(First.Replace("Before", "After")));
        Assert.That(File.ReadAllText(_second), Is.EqualTo(Second.Replace("1", "3")));
    }

    [Test]
    public async Task LateWriteFailure_ReportsVerifiedNeighborsWithoutAGroupSummary()
    {
        var third = Path.Combine(_root, "C.cs");
        File.WriteAllText(third, "class C {}");
        using var locked = OperatingSystem.IsWindows() ? File.OpenRead(_second) : null;
        var mode = OperatingSystem.IsWindows() ? UnixFileMode.None : File.GetUnixFileMode(_folder);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                if (Environment.UserName == "root")
                {
                    Assert.Ignore("Root can still stage replacements in a read-only folder.");
                }
            }

            var output = await TestCli.Run(_root, ["--summary", "edit", "A.cs", "--replace-comment", "Before", "After",
                "--next", "Other/B.cs", "--replace", "1", "2", "--next", "C.cs", "--replace", "C", "D", "--apply"], 1);
            var expected = "Verified A.cs (1 change from group 1)\nWrite failed Other/B.cs (1 change from group 2)\n"
                + "Verified C.cs (1 change from group 3)\n";
            Assert.That(output.Replace('\\', '/'), Does.StartWith(expected.ReplaceLineEndings())
                .And.Not.Contain("made").And.Not.Contain("No groups applied").And.Not.Contain("rolled back"));
            Assert.That(File.ReadAllText(_first), Is.EqualTo(First.Replace("Before", "After")));
            Assert.That(File.ReadAllText(_second), Is.EqualTo(Second));
            Assert.That(File.ReadAllText(third), Is.EqualTo("class D {}"));
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_folder, mode);
            }
        }
    }

    [TestCase(true, "Unverified")]
    [TestCase(false, "Write failed")]
    public void UnconfirmedResultsNeverClaimVerification(bool replaced, string expected)
    {
        // Arrange
        var sut = new ChangeReport();
        var outcome = new WriteOutcome { Path = _first, Replaced = replaced, Error = "Not verified" };

        // Act
        var status = sut.WriteStatus(outcome);

        // Assert
        Assert.That(status, Is.EqualTo(expected));
    }
}
