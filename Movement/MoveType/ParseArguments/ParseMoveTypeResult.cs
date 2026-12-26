namespace EditBear.Movement;

public class ParseMoveTypeResult
{
    public required PrepareTypeMoveRequest Move { get; set; }
    public List<string> Projects { get; set; } = [];
}
