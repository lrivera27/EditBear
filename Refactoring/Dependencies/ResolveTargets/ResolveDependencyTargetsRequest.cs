namespace EditBear.Refactoring;

public class ResolveDependencyTargetsRequest
{
    public required RefactoringProject Project { get; set; }
    public List<string> Names { get; set; } = [];
    public bool Shared { get; set; }
    public string? FixtureName { get; set; }
}
