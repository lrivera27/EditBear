using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringPlan
{
    public required List<SourceChange> Changes { get; set; }
    public required List<string> Messages { get; set; }
    public required List<string> Summary { get; set; }
}
