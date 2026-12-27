using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Discovery.Inspect;

public class IndexInspectionSourceResult
{
    public required SourceText Text { get; set; }
    public required SyntaxNode Root { get; set; }
    public IReadOnlyList<InspectionMember> Members { get; set; } = Array.Empty<InspectionMember>();
    public IReadOnlyList<InspectionSection> Outline { get; set; } = Array.Empty<InspectionSection>();
}
