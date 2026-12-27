namespace EditBear.Generation;

public class ResolvePropertyTargetsResult
{
    public bool IncludeConstructor { get; set; }
    public List<PropertyImplementationTarget> Targets { get; set; } = [];
}
