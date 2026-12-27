using EditBear.Writing;

namespace EditBear.Editing;

public class EditingResult
{
    public required EditingPlan Plan { get; set; }
    public List<WriteOutcome> Writes { get; set; } = [];
}
