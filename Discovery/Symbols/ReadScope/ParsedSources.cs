using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

internal class ParsedSources
{
    public List<SyntaxTree> Trees { get; } = [];
    public string? Error { get; set; }
}
