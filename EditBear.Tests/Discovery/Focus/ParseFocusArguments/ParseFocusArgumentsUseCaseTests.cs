using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus.ParseFocusArguments;

public class ParseFocusArgumentsUseCaseTests
{
    [Test]
    public void LiteralSearchLeavesPipedTextUnread()
    {
        // Arrange
        using var input = new StringReader("Unrelated task");
        var sut = new ParseFocusArgumentsUseCase(input);

        // Act
        var result = sut.Execute(["focus", "Store", "--root", "."]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<FocusRequest>.Success>());
        Assert.That(input.ReadToEnd(), Is.EqualTo("Unrelated task"));
    }

    [Test]
    public void InvalidRootFailsBeforeReadingTheTask()
    {
        // Arrange
        using var input = new StringReader("Search Store");
        var sut = new ParseFocusArgumentsUseCase(input);

        // Act
        var result = sut.Execute(["focus", "--task", "--root", ""]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<FocusRequest>.Failure>());
        Assert.That(input.ReadToEnd(), Is.EqualTo("Search Store"));
    }

    [Test]
    public void TaskInputStopsAfterTheFirstExcessCharacter()
    {
        // Arrange
        var description = new string('a', ParseFocusQueryUseCase.MaximumTaskLength);
        using var input = new StringReader(description + "xunread");
        var sut = new ParseFocusArgumentsUseCase(input);

        // Act
        var result = sut.Execute(["focus", "--task"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<FocusRequest>.Success>());
        Assert.That(input.ReadToEnd(), Is.EqualTo("unread"));
    }
}
