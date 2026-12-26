using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.Implement.GeneratePropertyImplementations;

public class GeneratePropertyImplementationsUseCaseTests
{
    [Test]
    public void UnsupportedLanguageReturnsTheInvalidDestinationToDirectCallers()
    {
        // Arrange
        var rules = new GenerationRules();
        var csharp = new CSharpPropertyRenderer(rules);
        var visualBasic = new VisualBasicPropertyRenderer(rules);
        var sut = new GeneratePropertyImplementationsUseCase(csharp, visualBasic);
        var contract = new ReadPropertyContractResult
        {
            Path = "I.cs",
            Source = "namespace Example; public interface I { int Count { get; set; } }",
            Namespace = "Example",
            Name = "I",
            Properties = [new InterfaceProperty { Name = "Count", Type = "int", Writable = true }]
        };
        var target = new PropertyImplementationTarget
        {
            Path = "Unknown.txt",
            ClassName = "Unknown",
            Language = (ImplementationLanguage)(-1)
        };
        var request = new GeneratePropertyImplementationsRequest
        {
            Contract = contract,
            Targets = [target]
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Invalid implementation destination: Unknown.txt"));
    }
}
