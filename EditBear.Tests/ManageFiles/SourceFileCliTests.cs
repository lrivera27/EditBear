using System.Text;
using EditBear.Movement;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.ManageFiles;

[TestFixture]
public class SourceFileCliTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-files-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task DeleteFiles_ReportsOnlyNamedFiles(string mode, bool apply)
    {
        var first = Write("A.cs");
        var second = Write("B.vb");
        var other = Write("Other.cs");

        var output = await TestCli.Run(_directory, ["--summary", "delete-files", "A.cs", "B.vb", mode], 0);

        var label = apply ? "Deleted" : "Would delete";
        Assert.That(output, Does.Contain($"{label} A.cs").And.Contain($"{label} B.vb"));
        Assert.That(output.Contains("deleted 2 files. Verified 2 files"), Is.EqualTo(apply));
        Assert.That(File.Exists(first), Is.EqualTo(!apply));
        Assert.That(File.Exists(second), Is.EqualTo(!apply));
        Assert.That(File.ReadAllText(other), Is.EqualTo("Other.cs"));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(apply ? 1 : 3));
    }

    [TestCase("Missing.cs")]
    [TestCase("./A.cs")]
    [TestCase("B.txt")]
    [TestCase("*.cs")]
    [TestCase("?.cs")]
    [TestCase("Folder.cs")]
    [TestCase("--preview")]
    public async Task DeleteFiles_InvalidSecondPathPreservesEveryFile(string invalid)
    {
        var first = Write("A.cs");
        var other = Write("B.txt");
        Directory.CreateDirectory(Path.Combine(_directory, "Folder.cs"));

        var output = await TestCli.Run(_directory, ["--summary", "delete-files", "A.cs", invalid, "--apply"], 1);

        Assert.That(output, Does.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("A.cs"));
        Assert.That(File.ReadAllText(other), Is.EqualTo("B.txt"));
    }

    [Test]
    public async Task DeleteFiles_ReadOnlyFileStopsTheGroup()
    {
        var first = Write("A.cs");
        var second = Write("B.vb");
        File.SetAttributes(second, FileAttributes.ReadOnly);
        try
        {
            await TestCli.Run(_directory, ["delete-files", "A.cs", "B.vb", "--apply"], 1);

            Assert.That(File.Exists(first), Is.True);
            Assert.That(File.Exists(second), Is.True);
        }
        finally
        {
            File.SetAttributes(second, FileAttributes.Normal);
        }
    }

    [Test]
    public void DeleteFilesRejectsTheFirstMissingFileWithoutPartialEdits()
    {
        // Arrange
        var first = Write("A.cs");
        var missing = Path.Combine(_directory, "Missing.cs");
        var paths = new MovementPaths();
        var sut = new PlanDeletionsUseCase(paths);

        // Act
        var plans = sut.Execute([first, missing, "Invalid.txt"]);

        // Assert
        Assert.That(plans, Has
            .Property("Error")
            .Contains(missing));
        Assert.That(plans is Result<MovementPlan>.Failure { HasPartialResult: false }, Is.True);
        Assert.That(File.ReadAllText(first), Is.EqualTo("A.cs"));
    }

    [Test]
    public void DeleteFilesRejectsInterveningSaves()
    {
        // Arrange
        var first = Write("A.cs");
        var second = Write("B.vb");
        var plan = new MovementPlan
        {
            Removals =
            [
                new Removal { Path = first, Original = File.ReadAllBytes(first) },
                new Removal { Path = second, Original = File.ReadAllBytes(second) }
            ]
        };
        var request = new CommitMovementRequest { Plan = plan };
        var paths = new MovementPaths();
        var writer = new SourceWriter();
        var sut = new CommitMovementUseCase(writer, paths);
        File.WriteAllText(second, "C.vb");

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<CommitMovementResult>.Failure>());
        Assert.That(File.ReadAllText(first), Is.EqualTo("A.cs"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("C.vb"));
    }

    [TestCase("Tests.cs", "--preview", false)]
    [TestCase("Tests.cs", "--apply", true)]
    [TestCase("Tests.vb", "--apply", true)]
    public async Task MoveFile_CopiesExactBytesBeforeRemovingTheSource(string name, string mode, bool apply)
    {
        var source = Path.Combine(_directory, name);
        var destination = Path.Combine(_directory, "New", name);
        File.WriteAllText(source, "// café\r\n", Encoding.Unicode);
        var original = File.ReadAllBytes(source);

        var output = await TestCli.Run(_directory, ["--summary", "move-file", name, "New/" + name, mode], 0);

        Assert.That(File.Exists(source), Is.EqualTo(!apply));
        Assert.That(Directory.Exists(Path.Combine(_directory, "New")), Is.EqualTo(apply));
        Assert.That(File.ReadAllBytes(apply ? destination : source), Is.EqualTo(original));
        Assert.That(output.Contains("moved 1 file. Verified 2 files"), Is.EqualTo(apply));
    }

    [TestCase("Other.cs")]
    [TestCase("A.cs")]
    [TestCase("New.vb")]
    [TestCase("Other.cs/New.cs")]
    [TestCase("Other.cs/Nested/New.cs")]
    public async Task MoveFile_RejectsConflictingDestinations(string destination)
    {
        var source = Write("A.cs");
        var other = Write("Other.cs");

        await TestCli.Run(_directory, ["move-file", "A.cs", destination, "--apply"], 1);

        Assert.That(File.ReadAllText(source), Is.EqualTo("A.cs"));
        Assert.That(File.ReadAllText(other), Is.EqualTo("Other.cs"));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(2));
    }

    [TestCase("delete-files")]
    [TestCase("move-file")]
    public async Task Removal_RequiresAnExplicitMode(string command)
    {
        var path = Write("A.cs");
        var arguments = new List<string> { command, "A.cs" };
        if (command == "move-file")
        {
            arguments.Add("New.cs");
        }

        var error = await TestCli.Run(_directory, arguments, 1);

        Assert.That(error, Does.Contain("--preview").And.Contain("--apply"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("A.cs"));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task DeleteFiles_ReportsVerifiedRemovalWithoutSummary()
    {
        var path = Write("A.cs");

        var output = await TestCli.Run(_directory, ["delete-files", "A.cs", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified removal of 1 file.").And.Not.Contain("written"));
        Assert.That(File.Exists(path), Is.False);
    }

    private string Write(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, name);
        return path;
    }
}
