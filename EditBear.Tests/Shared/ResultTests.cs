using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class ResultTests
{
    [Test]
    public void FailureRetainsTheTypedPartialResultAtItsSource()
    {
        // Arrange
        var earlier = new List<string> { "Load" };

        // Act
        var sut = new Result<List<string>>.Failure("Missing name.", earlier);

        // Assert
        Assert.That(sut.HasPartialResult, Is.True);
        Assert.That(sut.PartialResult, Is.SameAs(earlier));
    }

    [Test]
    public void ZeroIsADeliberatePartialValue()
    {
        // Arrange
        var message = "Counting stopped.";

        // Act
        var sut = new Result<int>.Failure(message, 0);

        // Assert
        Assert.That(sut.HasPartialResult, Is.True);
        Assert.That(sut.PartialResult, Is.Zero);
    }

    [Test]
    public void FailureKeepsItsPartialResultWhenTheNextStepUsesTheSameType()
    {
        // Arrange
        var sut = new Result<string>.Failure("Missing name.", "Earlier matches");
        var next = new ReadMemberNameUseCase();

        // Act
        var result = sut.Bind(next);

        // Assert
        Assert.That(next.Calls, Is.Zero);
        Assert.That(result, Has
            .Property("PartialResult")
            .EqualTo("Earlier matches"));
    }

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

    [Test]
    public void FailurePreservesTheErrorAndSkipsTheNextUseCase()
    {
        // Arrange
        var sut = (IResult<string>)new Result<string>.Failure("Missing name.", "Previous matches");
        var next = new CountCharactersUseCase();

        // Act
        var result = sut.Bind(next);

        // Assert
        Assert.That(next.Calls, Is.Zero);
        Assert.That(result, Is.TypeOf<Result<int>.Failure>());
        var failure = (Result<int>.Failure)result;
        Assert.That(failure.Error, Is.EqualTo("Missing name."));
        Assert.That(failure.HasPartialResult, Is.False);
    }
}
