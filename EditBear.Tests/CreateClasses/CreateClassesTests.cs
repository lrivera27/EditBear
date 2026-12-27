using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.CreateClasses;

public class CreateClassesTests
{
    [Test]
    public void DeclarationsKeepRequestOrder()
    {
        // Arrange
        var sut = new CreateClassesUseCase();
        var first = new CreateClassesRequest
        {
            Directory = ".",
            Names = ["OrderService"],
            Visibility = "public"
        };
        var second = new CreateClassesRequest
        {
            Directory = ".",
            Names = ["RefundOrderUseCase"],
            Visibility = "public",
            Modifier = "abstract"
        };

        // Act
        var result = sut.Execute([first, second]);

        // Assert
        Assert.That(result is Result<GenerationPlan>.Success
        {
            Value.Changes: [{ Text: "public class OrderService\n{\n}\n" }, { Text: "public abstract class RefundOrderUseCase\n{\n}\n" }]
        }, Is.True);
    }

    [TestCase("public", null, "public class OrderService\n{\n}\n")]
    [TestCase("internal", "sealed", "internal sealed class OrderService\n{\n}\n")]
    [TestCase("public", "abstract", "public abstract class OrderService\n{\n}\n")]
    [TestCase("internal", "static", "internal static class OrderService\n{\n}\n")]
    public void RenderRequestedClass(string visibility, string? modifier, string expected)
    {
        // Arrange
        var sut = new CreateClassesUseCase();
        var request = new CreateClassesRequest
        {
            Directory = ".",
            Names = ["OrderService"],
            Visibility = visibility,
            Modifier = modifier
        };

        // Act
        var result = sut.Execute([request]);

        // Assert
        Assert.That(result is Result<GenerationPlan>.Success { Value.Changes: [{ Text: var text }] } && text == expected, Is.True);
    }

    [TestCase("")]
    [TestCase("OrderService refund-order")]
    [TestCase("OrderService OrderService")]
    public void RejectInvalidBatchesBeforeProducingDeclarations(string names)
    {
        // Arrange
        var rules = new GenerationRules();
        var parse = new ParseCreateClassesArgumentsUseCase(rules);
        var create = new CreateClassesUseCase();
        var sut = new CreateClassesOrchestrator(parse, create);
        var arguments = names
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        var input = new CreateClassesArguments { Arguments = arguments, Print = true };

        // Act
        var result = sut.Orchestrate(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
    }
}
