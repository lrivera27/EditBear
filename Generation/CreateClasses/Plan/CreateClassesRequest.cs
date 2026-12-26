namespace EditBear.Generation;

public class CreateClassesRequest
{
    public required string Directory { get; set; }
    public string? Namespace { get; set; }
    public required List<string> Names { get; set; }
    public required string Visibility { get; set; }
    public string? Modifier { get; set; }
}
