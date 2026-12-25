using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Discovery.Symbols;

public class LookupScope
{
    public List<SyntaxTree> Sources { get; set; } = [];
    public List<SyntaxTree> Library { get; set; } = [];
    public bool ImplicitUsings { get; set; }
    public bool LibraryUsings { get; set; }
    public string? ReadFailure { get; set; }
    public string? Error { get; set; }
    public CSharpCompilation? Compilation { get; set; }
}
