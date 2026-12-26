using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Discovery.Symbols;

public class CompileScopeResult : LookupScope
{
    public required CSharpCompilation Compilation { get; init; }
}
