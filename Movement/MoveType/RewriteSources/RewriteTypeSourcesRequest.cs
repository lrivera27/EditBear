using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class RewriteTypeSourcesRequest
    : ICombinedRequest<Dictionary<MovementProject, CSharpCompilation>, ResolveTypeMoveResult, RewriteTypeSourcesRequest>
{
    public required Dictionary<MovementProject, CSharpCompilation> Projects { get; set; }
    public required ResolveTypeMoveResult Move { get; set; }

    public static RewriteTypeSourcesRequest From(Dictionary<MovementProject, CSharpCompilation> projects, ResolveTypeMoveResult move) =>
        new RewriteTypeSourcesRequest { Projects = projects, Move = move };
}
