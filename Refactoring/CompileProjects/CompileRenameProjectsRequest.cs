using EditBear.Editing;

namespace EditBear.Refactoring;

public class CompileRenameProjectsRequest
{
    public required RefactoringProject Source { get; set; }
    public required List<RenameProject> Projects { get; set; }
    public required Dictionary<string, ProjectLibraries> Libraries { get; set; }
}
