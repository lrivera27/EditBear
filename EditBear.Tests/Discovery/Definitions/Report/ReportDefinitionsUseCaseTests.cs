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
        var sut = new ReportDefinitionsUseCase(output);
        var query = new DefinitionsRequest { Names = ["Store"], CountOnly = true };
        var scan = new DefinitionsResult();
        scan.Matches["Store"] = new DefinitionMatches { Count = 2 };
        var request = new ReportDefinitionsRequest { Query = query, Scan = scan };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<Unit>.Success>());
        Assert.That(output.ToString(), Is.EqualTo("Store name candidates: 2\n"));
    }

    [TestCase(true, "")]
    [TestCase(false, "Definition Store.cs:3\n")]
    public void IncompleteScanReturnsFailureWithoutPrintingTotals(bool countOnly, string expectedOutput)
    {
        // Arrange
        using var output = new StringWriter { NewLine = "\n" };
        var sut = new ReportDefinitionsUseCase(output);
        var query = new DefinitionsRequest { Names = ["Store", "Load"], CountOnly = countOnly };
        var scan = new DefinitionsResult { Error = "Unreadable file." };
        scan.Matches["Store"] = new DefinitionMatches
        {
            Count = 1,
            Locations = [new DefinitionLocation { Path = "Store.cs", Line = 3 }]
        };
        var request = new ReportDefinitionsRequest { Query = query, Scan = scan };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<Unit>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Search incomplete. Unreadable file."));
        Assert.That(result, Has.Property("PartialOutput").Null);
        Assert.That(output.ToString(), Is.EqualTo(expectedOutput));
    }

    [Test]
    public void UpstreamFailureSkipsReporting()
    {
        // Arrange
        using var output = new StringWriter();
        var sut = new ReportDefinitionsUseCase(output);
        var request = new Result<ReportDefinitionsRequest>.Failure("Missing selector.");

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Missing selector."));
        Assert.That(output.ToString(), Is.Empty);
    }
}
