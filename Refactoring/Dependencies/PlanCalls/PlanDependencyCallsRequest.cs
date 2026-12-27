using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class PlanDependencyCallsRequest :
    ICombinedRequest<PlanDependencyConstructorsResult, ParseDependencyResult, PlanDependencyCallsRequest>
{
    public required RefactoringProject Project { get; set; }
    public required HashSet<INamedTypeSymbol> Targets { get; set; }
    public required string Type { get; set; }
    public required string Name { get; set; }
    public string? Argument { get; set; }
    public bool IncludeContext { get; set; }
    public int? Position { get; set; }

    public static PlanDependencyCallsRequest From(PlanDependencyConstructorsResult constructors, ParseDependencyResult options)
    {
        var dependency = constructors.Signature;

        return new PlanDependencyCallsRequest
        {
            Project = options.Selection.Project,
            Targets = new HashSet<INamedTypeSymbol>(dependency.Targets.Keys, SymbolEqualityComparer.Default),
            Type = dependency.Type,
            Name = dependency.Name,
            Argument = options.Argument,
            IncludeContext = options.Context,
            Position = options.Position
        };
    }
}
