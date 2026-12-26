namespace EditBear.Editing;

public class CheckEditingRequest
{
    public required CheckFormattingRequest Formatting { get; set; }
    public required ResolveEditProjectsRequest Selection { get; set; }
}
