namespace EditBear.Refactoring;

public class ReadTestUsageRequest
{
    public required RefactoringProject Project { get; set; }
    public List<string> Inputs { get; set; } = [];
    public bool RequireHelper { get; set; }
}
