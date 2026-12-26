namespace EditBear.Movement;

public class MovementRequest
{
    public required string Verb { get; set; }
    public List<string> Arguments { get; set; } = [];
    public bool Preview { get; set; }
}
