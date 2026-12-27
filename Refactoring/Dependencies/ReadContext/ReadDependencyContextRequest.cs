using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ReadDependencyContextRequest :
    ICombinedRequest<ResolveDependencyTargetsResult, ParseDependencyResult, ReadDependencyContextRequest>
{
    public required ICollection<INamedTypeSymbol> Targets { get; set; }
    public RefactoringProject? Project { get; set; }

    public static ReadDependencyContextRequest From(ResolveDependencyTargetsResult targets, ParseDependencyResult options)
    {
        return new ReadDependencyContextRequest
        {
            Targets = targets.Targets.Keys,
            Project = options.Context ? options.Selection.Project : null
        };
    }
}
