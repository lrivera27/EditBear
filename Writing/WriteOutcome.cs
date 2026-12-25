namespace EditBear.Writing;

public class WriteOutcome
{
    public required string Path { get; set; }
    public string? Error { get; set; }
    public bool Replaced { get; set; }
}
