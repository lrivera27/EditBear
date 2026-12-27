using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Discovery.Inspect;

public class IndexInspectionSourceResult
{
    public required SourceText Text { get; set; }
    public required SyntaxNode Root { get; set; }
    public List<InspectionMember> Members { get; set; } = [];
    public List<InspectionSection> Outline { get; set; } = [];
}
