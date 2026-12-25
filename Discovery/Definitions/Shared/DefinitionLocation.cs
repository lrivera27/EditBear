namespace EditBear.Discovery;

public class DefinitionLocation
{
    public string Path { get; set; } = string.Empty;
    public int Line { get; set; }
    public string? Method { get; set; }
}
