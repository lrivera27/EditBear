using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DependencyReferences
{
    public List<SimpleNameSyntax> Calls { get; set; } = [];
    public List<string> Samples { get; set; } = [];
    public int SampleCount { get; set; }
    public List<IMethodSymbol> Helpers { get; set; } = [];
}
