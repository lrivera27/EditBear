namespace EditBear.Discovery.Inspect;

public class IndexInspectionSourceRequest
    : ICombinedRequest<ReadInspectionSourceResult, InspectionRequest, IndexInspectionSourceRequest>
{
    public required ReadInspectionSourceResult Source { get; set; }
    public required InspectionRequest Selection { get; set; }

    public static IndexInspectionSourceRequest From(ReadInspectionSourceResult source, InspectionRequest selection)
    {
        return new IndexInspectionSourceRequest { Source = source, Selection = selection };
    }
}
