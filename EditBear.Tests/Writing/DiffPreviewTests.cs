using NUnit.Framework;

namespace EditBear.Tests.Writing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DiffPreviewTests
{
    private const string Original = "class Job\n{\n    int Value = 1; \n    int Keep = 3;\n    int Next = 1;\n}\n";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private string Source => Path.Combine(folder.FullName, "Job.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Source, Original);
    }

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [Test]
    public async Task ShowsOnlyTheFinalChangesWithIndentationAndTrailingSpaces()
    {
        // Arrange
        var arguments = new List<string>
        {
            "--summary", "edit", "Job.cs", "--replace=2", "= 1;", "= 2;",
            "--next", "Job.cs", "--replace=2", "= 2;", "= 8;", "--diff"
        };
        var bytes = File.ReadAllBytes(Source);

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        var text = output.ReplaceLineEndings("\n");
        Assert.That(text, Does.Contain("Would change Job.cs\n@@ -3 +3 @@\n-    int Value = 1;␠\n+    int Value = 8;␠"));
        Assert.That(text, Does.Contain("@@ -5 +5 @@\n-    int Next = 1;\n+    int Next = 8;"));
        Assert.That(text, Does.Not.Contain("Keep").And.Not.Contain("= 2;").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(Source), Is.EqualTo(bytes));
    }

    [Test]
    public async Task RefactoringOnlyShowsTheOriginalAndFinalNames()
    {
        // Arrange
        var arguments = new List<string>
        {
            "refactor", "rename", "Job.Value", "Middle", "--then", "rename", "Job.Middle", "Final", "--diff"
        };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        Assert.That(output.ReplaceLineEndings("\n"), Does.Contain("-    int Value = 1;␠\n+    int Final = 1;␠"));
        Assert.That(output, Does.Not.Contain("int Middle").And.Not.Contain("int Keep").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public async Task PreviewShowsTheNewInterfaceWithoutCreatingIt()
    {
        // Arrange
        var source = "public class Job\n{\n    public int Run() => 1;\n}\n";
        File.WriteAllText(Source, source);
        var contract = Path.Combine(folder.FullName, "IJob.cs");
        var arguments = new List<string> { "extract-interface", "Job.cs", "IJob.cs", "--diff" };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        var text = output.ReplaceLineEndings("\n");
        Assert.That(text, Does.Contain("Would change IJob.cs\n@@ -0,0 +1,4 @@\n+public interface IJob\n+{\n+    int Run();\n+}"));
        Assert.That(text, Does.Contain("-public class Job\n+public class Job : IJob"));
        Assert.That(File.Exists(contract), Is.False);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(source));
    }

    [Test]
    public async Task VisualBasicPreviewKeepsIndentationChangesVisible()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.vb");
        var source = "Class Item\r\n    Public Size As Integer\r\nEnd Class\r\n";
        File.WriteAllText(path, source);
        var arguments = new List<string> { "edit", "Item.vb", "--replace", "    Public", "  Public", "--diff" };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        Assert.That(output.ReplaceLineEndings("\n"), Does.Contain("-    Public Size As Integer\n+  Public Size As Integer"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [Test]
    public async Task ARejectedGroupNeverPrintsTheEarlierDiff()
    {
        // Arrange
        var arguments = new List<string>
        {
            "edit", "Job.cs", "--replace", "Value", "Count", "--next", "Job.cs", "--replace", "Missing", "Other", "--diff"
        };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("No groups applied.").And.Not.Contain("Would change").And.Not.Contain("@@"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public async Task ACompilerFailureBlocksDiffOutput()
    {
        // Arrange
        var arguments = new List<string> { "edit", "--check", "Job.cs", "--replace", "Value = 1", "Value = Missing", "--diff" };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("CS0103").And.Contain("No files written.").And.Not.Contain("@@"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public async Task EditsThatCancelReportNoNetChange()
    {
        // Arrange
        var arguments = new List<string>
        {
            "edit", "Job.cs", "--replace", "Value", "Count", "--next", "Job.cs", "--replace", "Count", "Value", "--diff"
        };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        Assert.That(output, Does.Contain("No net change Job.cs").And.Not.Contain("Would change").And.Not.Contain("@@"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public async Task AConflictingSecondRenamePreventsAnyDiff()
    {
        // Arrange
        var arguments = new List<string>
        {
            "refactor", "rename", "Job.Value", "Middle", "--then", "rename", "Job.Middle", "Next", "--diff"
        };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 1);

        // Assert
        Assert.That(output, Does.Contain("Conflict").And.Contain("No files written.").And.Not.Contain("@@"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }

    [Test]
    public async Task APathPreviewDoesNotDiscloseSourceLines()
    {
        // Arrange
        var arguments = new List<string> { "edit", "Job.cs", "--replace", "Value", "Count", "--preview" };

        // Act
        var output = await TestCli.Run(folder.FullName, arguments, 0);

        // Assert
        Assert.That(output.ReplaceLineEndings("\n"), Is.EqualTo("Would change Job.cs\n"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(Original));
    }
}
