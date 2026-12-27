using EditBear.Discovery.Inspect;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Inspect.ParseArguments;

public class ParseInspectionUseCaseTests
{
    [TestCase]
    [TestCase("inspect")]
    [TestCase("find", "Store.cs")]
    [TestCase("inspect", "Missing.cs", "--next")]
    public void RejectsMalformedArgumentsBeforeReadingAnyFile(params string[] arguments)
    {
        // Arrange
        var sut = new ParseInspectionUseCase();
        var input = arguments.ToList();

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<List<InspectionRequest>>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("inspect File [Method]"));
        Assert.That(result, Has.Property("PartialResult").Null);
    }
}
