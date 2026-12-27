using Microsoft.CodeAnalysis.Text;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionExcerptRequest :
    ICombinedRequest<ReadInspectionSourceResult, InspectionRequest, ReadInspectionExcerptRequest>,
    ICombinedRequest<IndexInspectionSourceResult, InspectionRequest, ReadInspectionExcerptRequest>
{
    public required SourceText Text { get; set; }
    public required InspectionRequest Selection { get; set; }
    public IndexInspectionSourceResult? Index { get; set; }

    public static ReadInspectionExcerptRequest From(ReadInspectionSourceResult source, InspectionRequest selection)
    {
        return new ReadInspectionExcerptRequest { Text = source.Text, Selection = selection };
    }

    public static ReadInspectionExcerptRequest From(IndexInspectionSourceResult index, InspectionRequest selection)
    {
        return new ReadInspectionExcerptRequest { Text = index.Text, Selection = selection, Index = index };
    }
}
