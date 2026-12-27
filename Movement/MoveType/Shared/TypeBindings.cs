using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class TypeBindings
{
    public List<string> Read(SemanticModel model, ResolveTypeMoveResult? move = null)
    {
        var names = new List<string>();
        var references = model.SyntaxTree
            .GetRoot()
            .DescendantNodes()
            .OfType<SimpleNameSyntax>();

        foreach (var name in references)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            if (symbol is null or INamespaceSymbol)
                continue;

            var text = symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            var expected = move == null ? text : Relocate(text, move);
            names.Add(expected);
        }

        return names;
    }

    private string Relocate(string text, ResolveTypeMoveResult move)
    {
        var original = $"{move.OldNamespace}.{move.ClassName}";
        var replacement = $"{move.NewNamespace}.{move.ClassName}";

        return text.Replace(original, replacement, StringComparison.Ordinal);
    }
}
