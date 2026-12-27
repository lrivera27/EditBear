using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus.FindCandidates;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class FindFocusCandidatesUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-candidates-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [TestCase(false, 4)]
    [TestCase(true, 12)]
    public void KeepsALateDeclarationWithinThePerFileLimit(bool fromDescription, int limit)
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sut = new FindFocusCandidatesUseCase(decoder);
        var file = new FocusFile { Path = Path.Combine(root.FullName, "Store.cs") };
        var methods = Enumerable
            .Range(1, 70)
            .Select(number => $"void Run{number}() => Read();");
        File.WriteAllText(file.Path, "class Store {\n" + string.Join("\n", methods) + "\nvoid Read() { }\n}");
        var request = new FindFocusCandidatesRequest
        {
            Query = new ParseFocusQueryResult { Names = ["Read"], FromDescription = fromDescription },
            Files = [file]
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Implementation").Count.EqualTo(limit));
        Assert.That(result, Has
            .Property("Value")
            .Property("Implementation")
            .Exactly(1)
            .Property("Declaration").True);
    }

    [Test]
    public void ReportsTheFirstReadFailureInRequestOrder()
    {
        // Arrange
        var decoder = new SourceDecoder();
        var sut = new FindFocusCandidatesUseCase(decoder);
        var first = new FocusFile { Path = Path.Combine(root.FullName, "Z.cs") };
        var second = new FocusFile { Path = Path.Combine(root.FullName, "A.vb") };
        var request = new FindFocusCandidatesRequest
        {
            Query = new ParseFocusQueryResult { Names = ["Read"] },
            Files = [first, second]
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<FindFocusCandidatesResult>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("Z.cs"));
    }
}
