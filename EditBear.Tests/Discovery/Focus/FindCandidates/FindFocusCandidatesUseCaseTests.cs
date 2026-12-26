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

    [Test]
    public void ReportsTheFirstReadFailureInRequestOrder()
    {
        // Arrange
        var decoder = new SourceDecoder();
        var testFileNames = new TestFileNames();
        var sut = new FindFocusCandidatesUseCase(decoder, testFileNames);
        var first = new FileInfo(Path.Combine(root.FullName, "Z.cs"));
        var second = new FileInfo(Path.Combine(root.FullName, "A.vb"));
        var request = new FindFocusCandidatesRequest
        {
            Directory = root,
            Terms = new FocusTerms { Names = ["Read"] },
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
