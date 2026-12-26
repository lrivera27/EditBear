namespace EditBear.Generation;

public class ResolveServiceRequest : ICombinedRequest<ReadServiceRegistrationsResult, ServiceSelection, ResolveServiceRequest>
{
    public required ReadServiceRegistrationsResult Catalog { get; set; }
    public required ServiceSelection Selection { get; set; }

    public static ResolveServiceRequest From(ReadServiceRegistrationsResult catalog, ServiceSelection selection) =>
        new ResolveServiceRequest { Catalog = catalog, Selection = selection };
}
