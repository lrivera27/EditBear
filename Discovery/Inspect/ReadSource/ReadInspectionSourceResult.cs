using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionSourceResult
{
    public required SourceText Text { get; set; }
    public SyntaxNode? Root { get; set; }
    public List<InspectionMember> Members { get; set; } = [];
    public List<InspectionSection> Outline { get; set; } = [];
}
