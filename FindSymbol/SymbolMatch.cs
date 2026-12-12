using Microsoft.CodeAnalysis.Text;

namespace EditBear.FindSymbol;

internal class SymbolMatch
{
    public string Path { get; set; } = string.Empty;
    public TextLine Line { get; set; }
    public MatchKind Kind { get; set; }
    public string Member { get; set; } = string.Empty;
}
