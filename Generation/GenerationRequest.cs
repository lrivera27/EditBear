namespace EditBear.Generation;

public class GenerationRequest
{
    public required string Verb { get; set; }
    public required List<string> Arguments { get; set; }
    public required GenerationMode Mode { get; set; }
    public bool ImplementMethod { get; set; }
}
