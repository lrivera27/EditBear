using Microsoft.CodeAnalysis.Text;

namespace EditBear.Generation;

public class ExtractionTarget
{
    public required string Path { get; set; }
    public required TextSpan Span { get; set; }
    public string? ExistingText { get; set; }
}
