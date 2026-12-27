namespace EditBear.Refactoring;

public class CompleteDependencyRequest :
    ICombinedRequest<PrepareDependencyReportResult, DescribeDependencyTestsResult, CompleteDependencyRequest>
{
    public required PrepareDependencyReportResult Report { get; set; }
    public required DescribeDependencyTestsResult Tests { get; set; }

    public static CompleteDependencyRequest From(PrepareDependencyReportResult report, DescribeDependencyTestsResult tests)
    {
        return new CompleteDependencyRequest { Report = report, Tests = tests };
    }
}
