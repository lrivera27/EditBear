using EditBear.Find;
using NUnit.Framework;

namespace EditBear.Tests.Find;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class FindCommandTests
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.cs");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        File.Delete(path);
    }

    [TestCase("Usage: EditBear find <name> <file.cs>", "find")]
    [TestCase("Usage: EditBear find <name> <file.cs>", "find", "Customer")]
    [TestCase("Usage: EditBear find <name> <file.cs>", "find", " ", "Input.cs")]
    [TestCase("Usage: EditBear find <name> <file.cs>", "find", "Customer", "Input.cs", "extra")]
    [TestCase("Expected a C# source file (.cs).", "find", "Customer", "Input.txt")]
    public void RejectsInvalidArgumentsBeforeReadingFiles(string expectedError, params string[] arguments)
    {
        // Arrange
        var sut = CreateCommand();
        var request = arguments.ToList();

        // Act
        var exitCode = sut.Run(request);

        // Assert
        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo(expectedError + Environment.NewLine));
    }

    [Test]
    public void ReportsUnreadableFileWithoutReportingMatches()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exitCode = sut.Run(["find", "Customer", path]);

        // Assert
        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(path));
    }

    [TestCase("class Customer { }", "{0}:1 class Customer\nCustomer declarations: 1\n")]
    [TestCase("class Other { }", "Customer declarations: 0\n")]
    public void ReportsMatchesAndCount(string source, string expectedOutput)
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(path, source);
        var expected = string.Format(expectedOutput, path);

        // Act
        var exitCode = sut.Run(["find", "Customer", path]);

        // Assert
        Assert.That(exitCode, Is.Zero);
        Assert.That(output.ToString().ReplaceLineEndings("\n"), Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    private FindCommand CreateCommand()
    {
        var readSourceFile = new ReadSourceFileUseCase();
        var findClass = new FindClassUseCase();
        return new FindCommand(readSourceFile, findClass, output, error);
    }
}
