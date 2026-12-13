namespace EditBear.ExtractTypes;

internal class ExtractTypesRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> TypeNames { get; set; } = [];
    public bool ExtractAll { get; set; }
}
