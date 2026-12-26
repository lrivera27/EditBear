using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class BindingCheck
{
    public required SimpleNameSyntax Name { get; set; }
    public required ISymbol Symbol { get; set; }
}
