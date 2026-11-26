using System.Text;

namespace EditBear.ExtractEnums;

internal class PlannedEnumExtraction
{
    public string SourcePath { get; set; } = string.Empty;
    public string TypesDirectory { get; set; } = string.Empty;
    public byte[] OriginalBytes { get; set; } = [];
    public Encoding Encoding { get; set; } = Encoding.UTF8;
    public EnumExtractionPlan Extraction { get; set; } = new();
    public List<string> Destinations { get; set; } = [];
    public List<string> NewDestinations { get; set; } = [];
    public string Error { get; set; } = string.Empty;
}
