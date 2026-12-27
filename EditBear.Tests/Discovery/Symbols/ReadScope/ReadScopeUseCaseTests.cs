using System.Text;
using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols.ReadScope;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ReadScopeUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-read-scope-");
    private readonly LookupRequest request = new() { Verb = "find", Selectors = ["Store"] };

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase("Store.cs", "class Store { }", "C#")]
    [TestCase("Store.VB", "Class Store\nEnd Class", "Visual Basic")]
    public void ParsesUnicodeSourceInTheLanguageOfTheFile(string file, string text, string language)
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var sut = new ReadScopeUseCase(sourceFiles);
        var path = Path.Combine(root.FullName, file);
        File.WriteAllText(path, text, Encoding.Unicode);
        var files = new PrepareLookupResult { Request = request, Paths = [path] };

        // Act
        var result = sut.Execute(files);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("ReadFailure").Null);
        Assert.That(result, Has
            .Property("Value")
            .Property("Sources").Some
            .Property("Options")
            .Property("Language")
            .EqualTo(language));
    }

    [Test]
    public void EmptyInputProducesACompleteEmptyScope()
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var sut = new ReadScopeUseCase(sourceFiles);
        var files = new PrepareLookupResult { Request = request };

        // Act
        var result = sut.Execute(files);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Sources").Empty);
        Assert.That(result, Has
            .Property("Value")
            .Property("ReadFailure").Null);
    }

    [Test]
    public void MissingFirstFileStopsTheSearch()
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var sut = new ReadScopeUseCase(sourceFiles);
        var missing = Path.Combine(root.FullName, "Missing.cs");
        var files = new PrepareLookupResult { Request = request, Paths = [missing] };

        // Act
        var result = sut.Execute(files);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .StartsWith("Search incomplete."));
        Assert.That(result, Has
            .Property("Error")
            .Contains("Missing.cs"));
    }

    [Test]
    public void KeepsOnlySourcesBeforeTheFirstFailureInPathOrder()
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sourceFiles = new LookupSourceFiles(decoder);
        var sut = new ReadScopeUseCase(sourceFiles);
        var first = Path.Combine(root.FullName, "A.cs");
        var missing = Path.Combine(root.FullName, "B.cs");
        var last = Path.Combine(root.FullName, "C.cs");
        File.WriteAllText(first, "class Store { }");
        File.WriteAllBytes(last, [0x80]);
        var files = new PrepareLookupResult { Request = request, Paths = [last, missing, first] };

        // Act
        var result = sut.Execute(files);

        // Assert
        Assert.That(result, Is.TypeOf<Result<ReadScopeResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Sources").Count.EqualTo(1));
        Assert.That(result, Has
            .Property("Value")
            .Property("ReadFailure")
            .Contains("B.cs"));
        Assert.That(files.Paths, Is.EqualTo(new List<string> { last, missing, first }));
    }
}
