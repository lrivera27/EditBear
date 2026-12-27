using EditBear.Writing;

namespace EditBear.Refactoring;

public class PrepareDependencyReportResult
{
    public required List<RefactoringEdit> Edits { get; set; }
    public SourceChange? Dependency { get; set; }
    public required List<string> Messages { get; set; }
    public required string Summary { get; set; }
}
