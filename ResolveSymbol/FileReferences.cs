using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal class FileReferences
{
    public List<SyntaxToken> Tokens { get; } = [];
    public string Incomplete { get; set; } = string.Empty;
}
