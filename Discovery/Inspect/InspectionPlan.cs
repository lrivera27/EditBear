namespace EditBear.Discovery.Inspect;

public class InspectionPlan
{
    public List<InspectionRequest> Requests { get; set; } = [];
    public string? Error { get; set; }
}
