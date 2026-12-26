using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationPlan
{
    public List<SourceChange> Changes { get; set; } = [];
    public Dictionary<string, string> Reused { get; set; } = new(SourcePaths.Comparer);
    public string? MethodSelector { get; set; }
    public string? ServiceName { get; set; }
    public int PropertyCount { get; set; }
    public int ConstructorAssignments { get; set; }
    public string? ContractPath { get; set; }
    public string? OriginalContract { get; set; }
}
