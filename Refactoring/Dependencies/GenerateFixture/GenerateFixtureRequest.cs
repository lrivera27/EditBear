using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class GenerateFixtureRequest : ICombinedRequest<DescribeDependencyTestsRequest, FixtureOptions, GenerateFixtureRequest>
{
    public required FixtureOptions Options { get; set; }
    public INamedTypeSymbol? Helper { get; set; }

    public static GenerateFixtureRequest From(DescribeDependencyTestsRequest usage, FixtureOptions options)
    {
        return new GenerateFixtureRequest { Options = options, Helper = usage.Helper };
    }
}
