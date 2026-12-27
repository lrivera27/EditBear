namespace EditBear.Refactoring;

public class ParseRefactoringArgumentsResult
{
    public required string Root { get; set; }
    public bool Apply { get; set; }
    public bool Diff { get; set; }
    public List<List<string>> Steps { get; set; } = [];
}
