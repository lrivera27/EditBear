using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.Thread;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ThreadParameterTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string Source => Path.Combine(folder.FullName, "Item.cs");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void ThreadingFollowsIntermediateCallersToTheSourceParameter()
    {
        // Arrange
        File.WriteAllText(Source, "class Item { int Read(int x) => x; int Load() => Read(1); int Forward() => Load(); int Source(int id) => Forward(); }");
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["change-signature", "Item.Load", "--thread", "id", "--from", "1",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.StartWith("Source: Item.Source(int).id"));
        Assert.That(output.ToString(), Does.Contain("threaded id into Item.Load and updated 2 calls. Verified 1 file"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Item { int Read(int x) => x; int Load(int id) => Read(id); int Forward(int id) => Load(id); int Source(int id) => Forward(id); }"));
    }

    [TestCase("int Missing() => Load();")]
    [TestCase("int Missing() => Load() + Cycle(); int Cycle() => Missing();")]
    public void AnUnconnectedBranchRejectsTheWholePlanEvenWhenAnotherCallerHasASource(string branch)
    {
        // Arrange
        var original = $"class Item {{ int Read(int x) => x; int Load() => Read(1); int Source(int id) => Load(); {branch} }}";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load", "--thread", "id", "--from", "1",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("No caller with a matching source parameter."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [TestCase("Read(1) + Read(1)")]
    [TestCase("Read(2)")]
    public void ThreadingRequiresExactlyOnePlaceholder(string expression)
    {
        // Arrange
        var original = $"class Item {{ int Read(int x) => x; int Load() => {expression}; int Source(int id) => Load(); }}";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load", "--thread", "id", "--from", "1",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Choose one literal, default or static argument."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void ThreadingRejectsAnExistingCallThatWouldSwitchOverloads(string mode)
    {
        // Arrange
        var original = "class Item { int Read(int x) => x; int Load() => Read(1); int Load(long x) => 0; int Go(int id) => Load() + Load(9); }";
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load()", "--thread", "id", "--from", "1",
            "--root", folder.FullName, mode]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("This would change binding at").And.Contain("for Load. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [Test]
    public void ThreadingCountsOnlyForwardedCallsWhenAnotherOverloadStillMatches()
    {
        // Arrange
        File.WriteAllText(Source, "class Item { int Read(int x) => x; int Load() => Read(1); int Load(long x) => 0; int Go(int id) => Load() + Load(9L); }");
        var sut = CreateCommand(summary: true);

        // Act
        var exit = sut.Run(["change-signature", "Item.Load()", "--thread", "id", "--from", "1",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("threaded id into Item.Load() and updated 1 calls. Verified 1 file"));
        Assert.That(File.ReadAllText(Source), Does.Contain("Load(id) + Load(9L)"));
    }

    [Test]
    public void ThreadingChecksOverloadsOfIntermediateCallers()
    {
        // Arrange
        var original = """
            class Item
            {
                int Read(int x) => x;
                int Load() => Read(1);
                int Forward() => Load();
                int Forward(long x) => 0;
                int Go(int id) => Forward() + Forward(9);
            }
            """;
        File.WriteAllText(Source, original);
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load()", "--thread", "id", "--from", "1",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("This would change binding at").And.Contain("for Forward. No files written."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [Test]
    public void ThreadingEscapesTheBoundSourceParameterInBothTheCallAndReport()
    {
        // Arrange
        File.WriteAllText(Source, "class Token {} class Item { Token Read(Token value) => value; Token Load() => Read(null); Token Go(Token @class) => Load(); }");
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["change-signature", "Item.Load()", "--thread", "token", "--from", "null",
            "--root", folder.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.StartWith("Source: Item.Go(Token).@class"));
        Assert.That(File.ReadAllText(Source), Does.Contain("Token Go(Token @class) => Load(@class);"));
    }

    private RefactoringCommand CreateCommand(bool summary = false)
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], summary, writer);
    }
}
