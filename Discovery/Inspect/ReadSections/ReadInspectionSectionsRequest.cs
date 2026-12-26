namespace EditBear.Discovery.Inspect;

public class ReadInspectionSectionsRequest
    : ICombinedRequest<ReadInspectionSourceResult, InspectionRequest, ReadInspectionSectionsRequest>
{
    public required ReadInspectionSourceResult Source { get; set; }
    public required InspectionRequest Selection { get; set; }

    public static ReadInspectionSectionsRequest From(ReadInspectionSourceResult source, InspectionRequest selection)
    {
        return new ReadInspectionSectionsRequest { Source = source, Selection = selection };
    }
}
