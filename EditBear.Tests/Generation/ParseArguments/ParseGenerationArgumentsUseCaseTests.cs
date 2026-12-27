using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.ParseArguments;

public class ParseGenerationArgumentsUseCaseTests
{
    [TestCase("implement I.cs C.cs --apply --verify", GenerationMode.Apply)]
    [TestCase("implement I.cs C.cs --verify", GenerationMode.Verify)]
    [TestCase("extract-enums A.cs Status", GenerationMode.ImplicitApply)]
    [TestCase("extract-enums A.cs Status --preview", GenerationMode.Preview)]
    [TestCase("Store --internal", GenerationMode.Print)]
    public void ResolvesTheModeWithoutChangingTheInput(string command, GenerationMode mode)
    {
        // Arrange
        var sut = new ParseGenerationArgumentsUseCase();
        var arguments = command
            .Split(' ')
            .ToList();

        // Act
        var result = sut.Execute(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Mode")
            .EqualTo(mode));
        Assert.That(string.Join(' ', arguments), Is.EqualTo(command));
    }

    [TestCase("extract-enums A.cs Status B.cs Kind", "Usage: extract-enums ... --preview|--apply")]
    [TestCase("implement I.cs C.cs --method Load --verify", "Usage: implement ... --preview|--apply")]
    [TestCase("create-service Report.cs Example --apply --verify", "Usage: create-service ... --preview|--apply")]
    [TestCase("create-classes Output Example Store --apply --preview", "Usage: specify just one mode.")]
    public void RejectsMissingOrConflictingModesBeforePlanning(string command, string message)
    {
        // Arrange
        var sut = new ParseGenerationArgumentsUseCase();
        var arguments = command
            .Split(' ')
            .ToList();

        // Act
        var result = sut.Execute(arguments);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo(message));
    }
}
