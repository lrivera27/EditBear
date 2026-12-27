using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Inspect;

public class InspectionMember
{
    public required SyntaxNode Node { get; set; }
    public string Owner { get; set; } = "";
    public string Name { get; set; } = "";
    public string Parameters { get; set; } = "";
    public string Signature => $"{Owner}.{Name}{Parameters}";
}
