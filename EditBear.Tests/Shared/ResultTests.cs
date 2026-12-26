using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class ResultTests
{
    [Test]
    public void SuccessPassesItsValueToTheNextUseCaseOnce()
    {
        // Arrange
        var sut = (IResult<string>)new Result<string>.Success("Load");
        var next = new CountCharactersUseCase();

        // Act
        var result = sut.Bind(next);

        // Assert
        Assert.That(next.Calls, Is.EqualTo(1));
        Assert.That(result, Is.TypeOf<Result<int>.Success>());
        Assert.That(((Result<int>.Success)result).Value, Is.EqualTo(4));
    }

    [TestCase(null)]
    [TestCase("Previous matches")]
    public void FailurePreservesTheErrorAndSkipsTheNextUseCase(string? partialOutput)
    {
        // Arrange
        var sut = (IResult<string>)new Result<string>.Failure("Missing name.", partialOutput);
        var next = new CountCharactersUseCase();

        // Act
        var result = sut.Bind(next);

        // Assert
        Assert.That(next.Calls, Is.Zero);
        Assert.That(result, Is.TypeOf<Result<int>.Failure>());
        var failure = (Result<int>.Failure)result;
        Assert.That(failure.Error, Is.EqualTo("Missing name."));
        Assert.That(failure.PartialOutput, Is.EqualTo(partialOutput));
    }
}
