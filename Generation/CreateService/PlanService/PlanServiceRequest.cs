namespace EditBear.Generation;

public class PlanServiceRequest : ICombinedRequest<ResolveServiceResult, ServiceDestination, PlanServiceRequest>
{
    public required ResolveServiceResult Service { get; set; }
    public required ServiceDestination Destination { get; set; }

    public static PlanServiceRequest From(ResolveServiceResult service, ServiceDestination destination) =>
        new PlanServiceRequest { Service = service, Destination = destination };
}
