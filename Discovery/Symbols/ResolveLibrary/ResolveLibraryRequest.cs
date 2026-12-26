namespace EditBear.Discovery.Symbols;

public class ResolveLibraryRequest
    : ICombinedRequest<ResolveCallerResult, LookupRequest, ResolveLibraryRequest>
{
    public required ResolveCallerResult Caller { get; set; }
    public required LookupRequest Lookup { get; set; }

    public static ResolveLibraryRequest From(ResolveCallerResult caller, LookupRequest lookup)
    {
        return new ResolveLibraryRequest { Caller = caller, Lookup = lookup };
    }
}
