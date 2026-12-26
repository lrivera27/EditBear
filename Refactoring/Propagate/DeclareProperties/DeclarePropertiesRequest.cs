using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DeclarePropertiesRequest :
    ICombinedRequest<ResolvePropagationResult, RefactoringProject, DeclarePropertiesRequest>
{
    public required RefactoringProject Project { get; set; }
    public List<PropagationModel> Models { get; set; } = [];
    public Dictionary<string, VariableDeclarationSyntax> Properties { get; set; } = [];

    public static DeclarePropertiesRequest From(ResolvePropagationResult resolved, RefactoringProject project) =>
        new DeclarePropertiesRequest
        {
            Project = project,
            Models = resolved.Models,
            Properties = resolved.Properties
        };
}
