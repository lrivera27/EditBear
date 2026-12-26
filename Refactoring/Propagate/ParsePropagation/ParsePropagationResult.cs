namespace EditBear.Refactoring;

public class ParsePropagationResult
{
    public const string InvalidArguments = "Supply two C# classes, properties and direct mappings.";

    public bool Discover { get; set; }
    public bool Multiple { get; set; }
    public List<string> Models { get; set; } = [];
    public List<string> Declarations { get; set; } = [];
    public List<string> Files { get; set; } = [];
    public List<string> Overrides { get; set; } = [];
}
