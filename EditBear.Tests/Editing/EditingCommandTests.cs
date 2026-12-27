using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class EditingCommandTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [TestCase("Item.cs", "class Item { int Read() => 5; }")]
    [TestCase("Item.vb", "Class Item\n Function Read() As Integer\n Return 5\n End Function\nEnd Class")]
    public void ScopedPreviewLeavesTheSourceUntouched(string name, string source)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, name);
        File.WriteAllText(path, source);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Read", "--replace", "5", "7", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Would change").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("int First = Missing; int Second = 5;")]
    [TestCase("int First = Missing, Second = 5;")]
    public void CompilerCheckRejectsMovingAnExistingErrorToAnotherField(string members)
    {
        // Arrange
        var source = $"class Item {{ {members} }}";
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, source);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", "--check", path,
            "--replace", "Missing", "4", "--replace", "5", "Missing", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0103").And.Contain("Missing"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
    }

    [TestCase("obj")]
    [TestCase("bin")]
    public void CompilerChecksIncludeExplicitTargetsOutsideTheProjectWalk(string excluded)
    {
        // Arrange
        var folderPath = folder.FullName;
        var directory = Directory.CreateDirectory(Path.Combine(folderPath, excluded));
        File.WriteAllText(Path.Combine(folderPath, "Item.csproj"), "<Project />");
        var first = Path.Combine(folderPath, "First.cs");
        var second = Path.Combine(directory.FullName, "Second.cs");
        File.WriteAllText(first, "class First { int Value = 1; }");
        File.WriteAllText(second, "class Second { int Value = 2; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--check", first, "--replace", "1", "3",
            "--next", second, "--replace", "2", "Missing", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0103").And.Contain("Missing").And.Contain("No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(first), Is.EqualTo("class First { int Value = 1; }"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class Second { int Value = 2; }"));
    }

    [Test]
    public void EarlierCompilerFailureWinsOverUnreadableRestoreDataInALaterProject()
    {
        // Arrange
        var firstProject = folder.CreateSubdirectory("First");
        var secondProject = folder.CreateSubdirectory("Second");
        var obj = secondProject.CreateSubdirectory("obj");
        File.WriteAllText(Path.Combine(firstProject.FullName, "First.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(secondProject.FullName, "Second.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(obj.FullName, "project.assets.json"), "{");
        File.WriteAllText(Path.Combine(obj.FullName, "project.nuget.cache"), "{}");
        var first = Path.Combine(firstProject.FullName, "First.cs");
        var second = Path.Combine(secondProject.FullName, "Second.cs");
        File.WriteAllText(first, "class First { int Value = 1; }");
        File.WriteAllText(second, "class Second { int Value = 2; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--check", first, "--replace", "1", "Missing",
            "--next", second, "--replace", "2", "3", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("CS0103").And.Contain("Missing").And.Contain("No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(first), Is.EqualTo("class First { int Value = 1; }"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class Second { int Value = 2; }"));
    }

    [Test]
    public void InvalidBuildSnapshotStopsWithoutFallingBackToRestore()
    {
        // Arrange
        var obj = folder.CreateSubdirectory("obj");
        File.WriteAllText(Path.Combine(folder.FullName, "Item.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(obj.FullName, "EditBear.references.json"), "{}");
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "class Item { int Value = 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--project-references", path, "--replace", "1", "2", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Refresh obj/EditBear.references.json using a successful build. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo("class Item { int Value = 1; }"));
    }

    [TestCase("{\"version\":\"3\",\"project\":{\"restore\":{}}}")]
    [TestCase("{\"version\":3,\"project\":[]}")]
    [TestCase("{\"version\":3,\"project\":{\"restore\":false}}")]
    public void InvalidRestoreFieldsProduceAnInputFailure(string assets)
    {
        // Arrange
        var obj = folder.CreateSubdirectory("obj");
        var project = Path.Combine(folder.FullName, "Item.csproj");
        File.WriteAllText(project, "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(obj.FullName, "project.assets.json"), assets);
        File.WriteAllText(Path.Combine(obj.FullName, "project.nuget.cache"), "{}");
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "class Item { int Value = 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--project-references", path, "--replace", "1", "2", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Could not verify restored inputs.").And.Contain("No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo("class Item { int Value = 1; }"));
    }

    [Test]
    public void DetailedMatchLinesUseTheSelectedMethodNamesAndSourcePositions()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "class Item {\n int Read() => 1;\n int Ready() => 1;\n}");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", "--details", path, "--in", "Read*", "--replace", "1", "2", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("matched 2 methods for 'Read*'. Read:2 Ready:3"));
    }

    [Test]
    public void SummaryReportsOneVerifiedCount()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "class A { int Get() => 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Get", "--replace", "1", "2", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output
            .ToString()
            .Split("Verified"), Has.Length.EqualTo(2));
        Assert.That(output.ToString(), Does.Contain("Verified 1 file in"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A { int Get() => 2; }"));
    }

    [Test]
    public void RepeatedTargetsReportBothGroupsWithOneVerifiedWrite()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "class A { int Get() => 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--details", path, "--replace", "1", "2",
            "--next", path, "--replace-total=1", "2", "3", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("Change 2 matched 1"));
        Assert.That(output.ToString(), Does.Contain("Change 1 --replace-total=1"));
        Assert.That(output.ToString(), Does.Contain("(2 changes from groups 1, 2)"));
        Assert.That(output.ToString(), Does.Contain("made 2 replacements. Verified 1 file in"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A { int Get() => 3; }"));
    }

    [TestCase("--replace-total=2", "Change 1 expected 2 but found 1.")]
    [TestCase("--replace=2", "Group 2. Change 2 expected 2 but found 1.")]
    public void SecondGroupFailureLeavesTheOriginalUntouched(string operation, string expected)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        File.WriteAllText(path, "class A { int Get() => 1; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--replace", "1", "2",
            "--next", path, operation, "2", "3", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(expected).And.Contain("No groups applied."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo("class A { int Get() => 1; }"));
    }

    [Test]
    public void MissingModeIsReportedEvenWhenParsingFails()
    {
        // Arrange
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", "--compact"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("No mode. Preview only. Use --apply to write."));
        Assert.That(error.ToString(), Does.Contain("--compact requires --preview."));
        Assert.That(output.ToString(), Is.Empty);
    }

    [Test]
    public void FormattingFailurePrecedesCompilerFailureAndSkipsWrites()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "A.cs");
        var original = "class A { int Get() {\n    return 1;\n} }";
        File.WriteAllText(path, original);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", "--check", "--check-format", path,
            "--replace", "return 1;", "\n    return Missing;", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("blank line at block boundary. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [Test]
    [Platform("Win")]
    public void LateWriteFailureReportsEachOutcomeOnceWithoutASummary()
    {
        // Arrange
        var first = Path.Combine(folder.FullName, "First.cs");
        var blocked = Path.Combine(folder.FullName, "Blocked.cs");
        var last = Path.Combine(folder.FullName, "Last.cs");
        File.WriteAllText(first, "class First { int N = 1; }");
        File.WriteAllText(blocked, "class Blocked { int N = 1; }");
        File.WriteAllText(last, "class Last { int N = 1; }");
        using var reader = File.Open(blocked, FileMode.Open, FileAccess.Read, FileShare.Read);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", first, blocked, last, "--replace", "1", "2", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Is.Not.Empty);
        var lines = output
            .ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Has.Length.EqualTo(3));
        Assert.That(lines[0], Does.StartWith("Verified ").And.EndWith("First.cs (1 change from group 1)"));
        Assert.That(lines[1], Does.StartWith("Write failed ").And.EndWith("Blocked.cs (1 change from group 1)"));
        Assert.That(lines[2], Does.StartWith("Verified ").And.EndWith("Last.cs (1 change from group 1)"));
        Assert.That(File.ReadAllText(first), Is.EqualTo("class First { int N = 2; }"));
        Assert.That(File.ReadAllText(blocked), Is.EqualTo("class Blocked { int N = 1; }"));
        Assert.That(File.ReadAllText(last), Is.EqualTo("class Last { int N = 2; }"));
    }

    [Test]
    [Platform("Linux")]
    public void CaseDistinctTargetsArePlannedIndependently()
    {
        // Arrange
        var first = Path.Combine(folder.FullName, "Api.cs");
        var second = Path.Combine(folder.FullName, "api.cs");
        File.WriteAllText(first, "class A { int Read() => 5; }");
        File.WriteAllText(second, "class B { int Read() => 5; }");
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", first, second, "--in", "Read", "--replace", "5", "7", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(first), Is.EqualTo("class A { int Read() => 7; }"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class B { int Read() => 7; }"));
    }
}
