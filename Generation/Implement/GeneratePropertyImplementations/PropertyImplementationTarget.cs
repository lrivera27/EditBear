namespace EditBear.Generation;

public class PropertyImplementationTarget
{
    public required string Path { get; set; }
    public required string ClassName { get; set; }
    public required ImplementationLanguage Language { get; set; }
}
