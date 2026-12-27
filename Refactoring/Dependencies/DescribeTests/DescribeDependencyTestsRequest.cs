using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class DescribeDependencyTestsRequest :
    ICombinedRequest<DescribeDependencyTestsRequest, SourceChange, DescribeDependencyTestsRequest>
{
    public Dictionary<string, TestInvocation?> Matches { get; set; } = [];
    public INamedTypeSymbol? Helper { get; set; }
    public SourceChange? Fixture { get; set; }

    public static DescribeDependencyTestsRequest From(DescribeDependencyTestsRequest usage, SourceChange fixture)
    {
        return new DescribeDependencyTestsRequest { Matches = usage.Matches, Helper = usage.Helper, Fixture = fixture };
    }
}
