namespace EditBear.Discovery;

public class FocusRequest
{
    public required DirectoryInfo Directory { get; set; }
    public List<string> Terms { get; set; } = [];
    public string? Description { get; set; }
}
