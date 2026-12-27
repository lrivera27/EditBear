namespace EditBear.Discovery.Inspect;

public class InspectionResult
{
    public List<InspectionSection> Sections { get => field ??= []; set; }
}
