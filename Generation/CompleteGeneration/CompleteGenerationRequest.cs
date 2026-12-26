namespace EditBear.Generation;

public class CompleteGenerationRequest
{
    public required GenerationPlan Plan { get; set; }
    public required GenerationMode Mode { get; set; }
}
