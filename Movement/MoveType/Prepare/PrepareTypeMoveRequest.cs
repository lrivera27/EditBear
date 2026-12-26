namespace EditBear.Movement;

public class PrepareTypeMoveRequest
{
    public required string Source { get; set; }
    public required string Target { get; set; }
    public required string Namespace { get; set; }
}
