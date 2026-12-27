using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class ResolveTypeMoveRequest : ICombinedRequest<Dictionary<MovementProject, CSharpCompilation>, PrepareTypeMoveResult, ResolveTypeMoveRequest>
{
    public required IEnumerable<MovementProject> Projects { get; set; }
    public required PrepareTypeMoveResult Move { get; set; }

    public static ResolveTypeMoveRequest From(Dictionary<MovementProject, CSharpCompilation> projects, PrepareTypeMoveResult move) =>
        new ResolveTypeMoveRequest { Projects = projects.Keys, Move = move };
}
