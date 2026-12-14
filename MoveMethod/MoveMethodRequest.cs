namespace EditBear.MoveMethod;

internal class MoveMethodRequest
{
    public string Source { get; set; } = string.Empty;
    public List<string> Selectors { get; set; } = [];
    public bool UpdateCallers { get; set; }
    public bool TestsOnly { get; set; }
    public string Destination { get; set; } = string.Empty;
    public string Anchor { get; set; } = string.Empty;
    public bool Before { get; set; }
    public bool Preview { get; set; }
}
