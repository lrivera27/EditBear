namespace EditBear.ExtractEnums;

public class EnumExtractionPlan
{
    public string RemainingSource { get; set; } = string.Empty;
    public Dictionary<string, string> EnumSources { get; set; } = new(StringComparer.Ordinal);
    public string Error { get; set; } = string.Empty;
}
