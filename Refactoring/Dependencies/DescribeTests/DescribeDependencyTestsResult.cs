using EditBear.Writing;

namespace EditBear.Refactoring;

public class DescribeDependencyTestsResult
{
    public required List<string> Messages { get; set; }
    public SourceChange? Fixture { get; set; }
}
