using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Definitions.Report;

public class ReportDefinitionsUseCaseTests
{
    [Test]
    public void CompletedScanReportsTheTotalAndReturnsSuccess()
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        var formatter = new DefinitionLocationFormatter();
        var sut = new ReportDefinitionsUseCase(output, formatter);
        var query = new DefinitionsRequest { Names = ["Store"], CountOnly = true };
        var request = new DefinitionsResult
        {
            Query = query,
            Matches = new Dictionary<string, DefinitionMatches> { ["Store"] = new DefinitionMatches { Count = 2 } }
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<Unit>.Success>());
        Assert.That(output.ToString(), Is.EqualTo("Store name candidates: 2\n"));
    }

    [Test]
    public void UpstreamFailureSkipsReporting()
    {
        // Arrange
        using var output = new StringWriter();
        var formatter = new DefinitionLocationFormatter();
        var sut = new ReportDefinitionsUseCase(output, formatter);
        var request = new Result<DefinitionsResult>.Failure("Missing selector.");

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Missing selector."));
        Assert.That(output.ToString(), Is.Empty);
    }
}
