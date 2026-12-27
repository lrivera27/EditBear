using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class CheckRefactoringResult
{
    public required List<SourceChange> Changes { get; set; }
    public required CheckFormattingRequest Formatting { get; set; }
}
