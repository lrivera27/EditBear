using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveDependencyRequest :
    ICombinedRequest<ResolveDependencyTargetsResult, ParseDependencyResult, ResolveDependencyRequest>
{
    public required RefactoringProject Project { get; set; }
    public required Dictionary<INamedTypeSymbol, ClassDeclarationSyntax> Targets { get; set; }
    public required string Type { get; set; }
    public bool Shared { get; set; }
    public bool Create { get; set; }

    public static ResolveDependencyRequest From(ResolveDependencyTargetsResult targets, ParseDependencyResult options)
    {
        return new ResolveDependencyRequest
        {
            Project = options.Selection.Project,
            Targets = targets.Targets,
            Type = options.Type,
            Shared = options.Selection.Shared,
            Create = options.Create
        };
    }
}
