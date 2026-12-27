using Microsoft.CodeAnalysis.Text;

namespace EditBear.Generation;

public class ExtractionTarget
{
    public required string Path { get; set; }
    public required TextSpan Span { get; set; }
    public required string Text { get; set; }
    public bool Reused { get; set; }
}
