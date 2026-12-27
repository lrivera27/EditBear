namespace EditBear.Generation;

public class PlanMethodImplementationRequest :
    ICombinedRequest<ResolveImplementationMethodResult, ParseImplementMethodResult, PlanMethodImplementationRequest>
{
    public required ResolveImplementationMethodResult Resolution { get; set; }
    public required string TargetPath { get; set; }
    public required string Selector { get; set; }
    public required string Body { get; set; }

    public static PlanMethodImplementationRequest From(
        ResolveImplementationMethodResult resolution,
        ParseImplementMethodResult parsed)
    {
        return new PlanMethodImplementationRequest
        {
            Resolution = resolution,
            TargetPath = parsed.Selection.TargetPath,
            Selector = parsed.Selection.Selector,
            Body = parsed.Body
        };
    }
}
