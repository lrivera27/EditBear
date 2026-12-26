using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class ConditionalBindTests
{
    [TestCase("Store.Load", 1)]
    [TestCase("Load", 0)]
    public void BothPathsCountOnlyTheMemberName(string name, int expectedReads)
    {
        // Arrange
        var read = new ReadMemberNameUseCase();
        var count = new CountCharactersUseCase();
        var sut = new CountMemberCharactersOrchestrator(read, count);
        var selector = new Result<string>.Success(name);

        // Act
        var result = sut.Orchestrate(selector);

        // Assert
        Assert.That(read.Calls, Is.EqualTo(expectedReads));
        Assert.That(count.Calls, Is.EqualTo(1));
        Assert.That(result, Is.TypeOf<Result<int>.Success>());
        Assert.That(((Result<int>.Success)result).Value, Is.EqualTo(4));
    }

    [Test]
    public void FailureInTheOptionalStepSkipsCounting()
    {
        // Arrange
        var read = new ReadMemberNameUseCase();
        var count = new CountCharactersUseCase();
        var sut = new CountMemberCharactersOrchestrator(read, count);
        var selector = new Result<string>.Success("Store.");

        // Act
        var result = sut.Orchestrate(selector);

        // Assert
        Assert.That(read.Calls, Is.EqualTo(1));
        Assert.That(count.Calls, Is.Zero);
        Assert.That(result, Is.TypeOf<Result<int>.Failure>());
        Assert.That(((Result<int>.Failure)result).Error, Is.EqualTo("Missing member name."));
    }

    [Test]
    public void EarlierFailureSkipsBothSteps()
    {
        // Arrange
        var read = new ReadMemberNameUseCase();
        var count = new CountCharactersUseCase();
        var sut = new CountMemberCharactersOrchestrator(read, count);
        var selector = new Result<string>.Failure("Missing selector.");

        // Act
        var result = sut.Orchestrate(selector);

        // Assert
        Assert.That(read.Calls, Is.Zero);
        Assert.That(count.Calls, Is.Zero);
        Assert.That(result, Is.TypeOf<Result<int>.Failure>());
        Assert.That(((Result<int>.Failure)result).Error, Is.EqualTo("Missing selector."));
    }
}
