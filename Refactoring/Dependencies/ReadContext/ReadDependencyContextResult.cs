namespace EditBear.Refactoring;

public class ReadDependencyContextResult
{
    public string? SourceRoot { get; set; }
    public List<string> Examples { get; set; } = [];
}
