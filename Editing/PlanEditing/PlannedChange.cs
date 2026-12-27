namespace EditBear.Editing;

public class PlannedChange
{
    public required EditStep Step { get; set; }
    public required EditSource Updated { get; set; }
}
