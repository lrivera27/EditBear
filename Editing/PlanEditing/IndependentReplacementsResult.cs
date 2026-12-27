namespace EditBear.Editing;

public class IndependentReplacementsResult
{
    public required EditSource Updated { get; set; }
    public required List<EditStep> Steps { get; set; }
}
