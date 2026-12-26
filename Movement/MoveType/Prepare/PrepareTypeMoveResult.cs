namespace EditBear.Movement;

public class PrepareTypeMoveResult
{
    public required Removal Source { get; set; }
    public required string Target { get; set; }
    public required string Namespace { get; set; }
}
