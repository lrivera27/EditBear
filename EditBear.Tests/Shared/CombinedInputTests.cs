using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class CombinedInputTests
{
    [Test]
    public void TwoSuccessesExecuteTheConsumerOnce()
    {
        // Arrange
        var sut = new DescribeCountUseCase();
        var name = new Result<string>.Success("Store");
        var count = new Result<int>.Success(2);

        // Act
        var result = sut.Execute(name, count);

        // Assert
        Assert.That(sut.Calls, Is.EqualTo(1));
        Assert.That(result, Has
            .Property("Value")
            .EqualTo("Store 2"));
    }

    [Test]
    public void AResultCanBeCombinedWithAnExistingValue()
    {
        // Arrange
        var sut = new DescribeCountUseCase();
        var name = new Result<string>.Success("Store");

        // Act
        var result = sut.Execute(name, 3);

        // Assert
        Assert.That(sut.Calls, Is.EqualTo(1));
        Assert.That(result, Has
            .Property("Value")
            .EqualTo("Store 3"));
    }

    [Test]
    public void APlainValueCannotBypassAnEarlierFailure()
    {
        // Arrange
        var sut = new DescribeCountUseCase();
        var name = new Result<string>.Failure("Missing name");

        // Act
        var result = sut.Execute(name, 3);

        // Assert
        Assert.That(sut.Calls, Is.Zero);
        Assert.That(result, Is.SameAs(name));
    }

    [TestCaseSource(nameof(FailedInputs))]
    public void TheFirstFailureSkipsTheConsumer(Result<string> name, Result<int> count, string expected)
    {
        // Arrange
        var sut = new DescribeCountUseCase();

        // Act
        var result = sut.Execute(name, count);

        // Assert
        Assert.That(sut.Calls, Is.Zero);
        Assert.That(result, Has
            .Property("Error")
            .EqualTo(expected));
    }

    public static IEnumerable<TestCaseData> FailedInputs()
    {
        var missing = new Result<string>.Failure("Missing name");
        var unreadable = new Result<int>.Failure("Unreadable file");

        yield return new TestCaseData(missing, new Result<int>.Success(1), "Missing name");

        yield return new TestCaseData(new Result<string>.Success("Store"), unreadable, "Unreadable file");

        yield return new TestCaseData(missing, unreadable, "Missing name");
    }
}
