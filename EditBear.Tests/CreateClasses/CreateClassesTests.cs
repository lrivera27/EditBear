using EditBear.CreateClasses;
using NUnit.Framework;

namespace EditBear.Tests.CreateClasses;

[TestFixture]
public class CreateClassesTests
{
    [Test]
    public void Execute_WithValidDefinitions_ReturnsClassesInRequestOrder()
    {
        var useCase = new CreateClassesUseCase();
        var definitions = new List<ClassDefinition>
        {
            new ClassDefinition
            {
                Name = "OrderService",
            },
            new ClassDefinition
            {
                Name = "RefundOrderUseCase",
                Accessibility = ClassAccessibility.Public,
                Modifier = ClassModifier.Abstract,
            },
        };

        var result = useCase.Execute(definitions);

        var expectedClasses = new List<string>
        {
            "public class OrderService\n{\n}",
            "public abstract class RefundOrderUseCase\n{\n}",
        };

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(result.Error, Is.Empty);
        Assert.That(result.Classes.Select(source => source.ReplaceLineEndings("\n")), Is.EqualTo(expectedClasses));
    }

    [TestCase(ClassAccessibility.Public, ClassModifier.None, "public class OrderService")]
    [TestCase(ClassAccessibility.Internal, ClassModifier.Sealed, "internal sealed class OrderService")]
    [TestCase(ClassAccessibility.Public, ClassModifier.Abstract, "public abstract class OrderService")]
    [TestCase(ClassAccessibility.Internal, ClassModifier.Static, "internal static class OrderService")]
    public void Execute_WithDeclarationOptions_RendersRequestedClass(
        ClassAccessibility accessibility,
        ClassModifier modifier,
        string expectedDeclaration)
    {
        var useCase = new CreateClassesUseCase();
        var definition = new ClassDefinition
        {
            Name = "OrderService",
            Accessibility = accessibility,
            Modifier = modifier,
        };

        var definitions = new List<ClassDefinition>
        {
            definition,
        };

        var result = useCase.Execute(definitions);

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(result.Classes.Single().ReplaceLineEndings("\n"), Is.EqualTo(expectedDeclaration + "\n{\n}"));
    }

    [TestCaseSource(nameof(RejectedBatches))]
    public void Execute_WithRejectedBatch_ReturnsNoClasses(IReadOnlyList<string> names)
    {
        var useCase = new CreateClassesUseCase();
        var definitions = names.Select(name => new ClassDefinition
        {
            Name = name,
        }).ToList();

        var result = useCase.Execute(definitions);

        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Classes, Is.Empty);
        Assert.That(result.Error, Is.Not.Empty);
    }

    private static IEnumerable<TestCaseData> RejectedBatches()
    {
        yield return new TestCaseData(new List<string>())
            .SetName("Execute_WithEmptyBatch_ReturnsNoClasses");

        yield return new TestCaseData(new List<string>
        {
            "OrderService",
            "refund-order",
        }).SetName("Execute_WithInvalidName_ReturnsNoClasses");

        yield return new TestCaseData(new List<string>
        {
            "OrderService",
            "OrderService",
        }).SetName("Execute_WithDuplicateName_ReturnsNoClasses");
    }
}
