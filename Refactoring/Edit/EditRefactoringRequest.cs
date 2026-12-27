using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class EditRefactoringRequest
{
    public required ParseEditingRequest Input { get; set; }
    public required List<SourceChange> Sources { get; set; }
}
