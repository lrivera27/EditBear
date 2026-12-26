namespace EditBear.Generation;

public class CheckGenerationRequest
{
    public required GenerationPlan Plan { get; set; }
    public required GenerationMode Mode { get; set; }
}
