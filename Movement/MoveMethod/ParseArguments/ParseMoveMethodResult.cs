namespace EditBear.Movement;

public class ParseMoveMethodResult
{
    public required ReadClassesRequest Files { get; set; }
    public required MethodSelection Selection { get; set; }
    public bool UpdateCallers { get; set; }
}
