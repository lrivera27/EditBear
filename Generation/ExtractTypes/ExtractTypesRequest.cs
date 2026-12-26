namespace EditBear.Generation;

public class ExtractTypesRequest
{
    public bool Enums { get; set; }
    public List<ExtractionSource> Sources { get; set; } = [];
}
