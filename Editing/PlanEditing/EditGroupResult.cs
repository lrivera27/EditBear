namespace EditBear.Editing;

public class EditGroupResult
{
    public List<EditStep> Steps { get; set; } = [];
    public Dictionary<int, int> ReplacementTotals { get; set; } = [];
}
