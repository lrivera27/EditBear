using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols.ParseLookup;

public class ParseLookupUseCaseTests
{
    [TestCase("find", "Load")]
    [TestCase("references", "@class")]
    [TestCase("callers", "Číst")]
    public void BareNamesDefaultToTheCurrentDirectory(string verb, string name)
    {
        // Arrange
        var sut = new ParseLookupUseCase([]);

        // Act
        var result = sut.Execute([verb, name]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Verb")
            .EqualTo(verb));
        Assert.That(result, Has
            .Property("Value")
            .Property("Path")
            .EqualTo("."));
        Assert.That(result, Has
            .Property("Value")
            .Property("Selectors")
            .EqualTo(new List<string> { name }));
        Assert.That(result, Has
            .Property("Value")
            .Property("IsNameLookup")
            .True);
    }

    [Test]
    public void BatchPreservesNameOrderAndAppliesFlagsAndPathToEveryName()
    {
        // Arrange
        var sut = new ParseLookupUseCase([]);
        var arguments = new List<string>
        {
            "find", "--count", "Load", "Example Folder/Store.cs", "--next", "Save", "--exclude-tests", "--next", "Load"
        };

        // Act
        var result = sut.Execute(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Path")
            .EqualTo("Example Folder/Store.cs"));
        Assert.That(result, Has
            .Property("Value")
            .Property("Selectors")
            .EqualTo(new List<string> { "Load", "Save", "Load" }));
        Assert.That(result, Has
            .Property("Value")
            .Property("CountOnly")
            .True);
        Assert.That(result, Has
            .Property("Value")
            .Property("ExcludeTests")
            .True);
    }

    [Test]
    public void RepeatedNamesWithoutAPathLeaveTheOriginalArgumentsIntact()
    {
        // Arrange
        var sut = new ParseLookupUseCase([]);
        var arguments = new List<string> { "callers", "Load", "--next", "Save", "--count" };

        // Act
        var result = sut.Execute(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Path")
            .EqualTo("."));
        Assert.That(result, Has
            .Property("Value")
            .Property("Selectors")
            .EqualTo(new List<string> { "Load", "Save" }));
        Assert.That(arguments, Is.EqualTo(new List<string> { "callers", "Load", "--next", "Save", "--count" }));
    }

    [TestCase("Usage: find", "find", "--next", "Save")]
    [TestCase("Usage: find", "find", "Load", "--next", "Save", "src")]
    [TestCase("after --next", "find", "Load", "--next", "--count", "--exclude-tests")]
    [TestCase("after --next", "references", "Store.Load", "--next")]
    [TestCase("Expected find")]
    [TestCase("Expected find", "definition", "A.cs", "1", "2")]
    [TestCase("Usage: find", "find", "--count")]
    [TestCase("Usage: find", "find", "Load", "src", "extra")]
    [TestCase("Usage: find", "find", "Load", "--unknown")]
    [TestCase("after --next", "find", "Load", "--next")]
    [TestCase("after --next", "callers", "Load", "--next", "--next", "Save")]
    [TestCase("bare name", "find", "Store.Load")]
    [TestCase("Invalid selector", "references", "Load", "--next", "Store..Save")]
    [TestCase("require --count", "callers", "Store.S*")]
    [TestCase("Invalid selector", "callers", " ")]
    public void RejectsInvalidLookups(string message, params string[] arguments)
    {
        // Arrange
        var sut = new ParseLookupUseCase([]);
        var input = arguments.ToList();

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains(message));
    }
}
