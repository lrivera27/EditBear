using Microsoft.CodeAnalysis;

namespace EditBear.Movement;

public class ResolveTypeMoveResult
{
    public required MovementProject Origin { get; set; }
    public required MovementProject Destination { get; set; }
    public required SyntaxTree Source { get; set; }
    public required Removal Removal { get; set; }
    public required string Target { get; set; }
    public required string OldNamespace { get; set; }
    public required string NewNamespace { get; set; }
    public required string ClassName { get; set; }
}
