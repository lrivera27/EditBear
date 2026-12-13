namespace EditBear.EditSource;

internal class MoveMethodRequest
{
    public string Source { get; set; } = string.Empty;
    public string Selector { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Anchor { get; set; } = string.Empty;
    public bool Before { get; set; }
    public bool Preview { get; set; }
}
