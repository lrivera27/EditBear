namespace EditBear.Generation;

public class ParseCreateServiceArgumentsResult
{
    public required string CompositionPath { get; set; }
    public required ServiceSelection Selection { get; set; }
    public required ServiceDestination Destination { get; set; }
}
