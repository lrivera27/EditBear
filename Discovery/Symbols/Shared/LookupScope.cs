using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class LookupScope
{
    public required LookupRequest Request { get; init; }
    public List<SyntaxTree> Sources { get; set; } = [];
    public List<SyntaxTree> Library { get; set; } = [];
    public string? ReadFailure { get; set; }
}
