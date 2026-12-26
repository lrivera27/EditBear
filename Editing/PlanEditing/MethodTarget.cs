using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Editing;

public class MethodTarget
{
    public required SyntaxNode Node { get; set; }
    public required string Name { get; set; }
    public required string Owner { get; set; }
    public required string Parameters { get; set; }
    public TextSpan? Body { get; set; }
    public bool Expression { get; set; }
    public int Line => Node
        .GetLocation()
        .GetLineSpan().StartLinePosition.Line + 1;
    public string Signature => $"{Owner}.{Name}({Parameters})";
}
