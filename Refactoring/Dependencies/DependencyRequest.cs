using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DependencyRequest
{
    public bool Shared { get; set; }
    public bool Create { get; set; }
    public bool Context { get; set; }
    public List<string> Inputs { get; set; } = [];
    public string? Fixture { get; set; }
    public string? Key { get; set; }
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public string Argument { get; set; } = "";
    public string? Documentation { get; set; }
    public int? Position { get; set; }
    public Dictionary<INamedTypeSymbol, ClassDeclarationSyntax> Targets { get; } = new(SymbolEqualityComparer.Default);
    public List<StatementSyntax> Statements { get; } = [];
    public int Calls { get; set; }
    public string? CreatedFile { get; set; }
}
