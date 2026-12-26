namespace EditBear.Discovery.Inspect;

public class ReadInspectionSectionsRequest
    : ICombinedRequest<IndexInspectionSourceResult, InspectionRequest, ReadInspectionSectionsRequest>
{
    public required IndexInspectionSourceResult Index { get; set; }
    public required InspectionRequest Selection { get; set; }

    public static ReadInspectionSectionsRequest From(IndexInspectionSourceResult index, InspectionRequest selection)
    {
        return new ReadInspectionSectionsRequest { Index = index, Selection = selection };
    }
}
