using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery.Symbols;

public class SymbolBinding
{
    public string? CheckSource(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        var conditional = root.ContainsDirectives && root
            .DescendantTrivia()
            .Any(item => item.IsKind(SyntaxKind.IfDirectiveTrivia));

        if (conditional)
            return $"{tree.FilePath}: conditional compilation";

        var diagnostic = tree
            .GetDiagnostics()
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

        return diagnostic?.ToString();
    }

    public InvocationExpressionSyntax? Invocation(SimpleNameSyntax name)
    {
        SyntaxNode? expression = name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access,
            MemberBindingExpressionSyntax binding when binding.Name == name => binding,
            _ => name
        };

        return expression.Parent is InvocationExpressionSyntax call && call.Expression == expression ? call : null;
    }

    public ISymbol Normalize(ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
            return (method.ReducedFrom ?? method.PartialDefinitionPart ?? method).OriginalDefinition;

        return symbol.OriginalDefinition;
    }
}
