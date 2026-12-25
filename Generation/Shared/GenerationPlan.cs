using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationPlan
{
    public List<SourceChange> Changes { get; set; } = [];
    public Dictionary<string, string> Reused { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string Action { get; set; } = string.Empty;
    public string? Report { get; set; }
    public string? ContractPath { get; set; }
    public string? OriginalContract { get; set; }
}
