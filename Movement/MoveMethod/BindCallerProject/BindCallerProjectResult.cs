using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class BindCallerProjectResult
{
    public required CSharpCompilation Compilation { get; set; }
    public required IMethodSymbol Method { get; set; }
    public HashSet<string> Imports { get; set; } = [];
}
