using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class LocalRename
{
    public static string Plan(RefactorProject project, SyntaxTree tree, SourceChange change)
    {
        var root = tree.GetCompilationUnitRoot();
        var lookup = CSharpMethod.Find(root, change.Scope);
        if (lookup.Node is not { } method)
        {
            return lookup.Error;
        }

        var original = project.Snapshot;
        var model = original.GetSemanticModel(tree);
        if (model.GetDiagnostics(method.Span).Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            return "Fix the method's compiler errors before renaming a local.";
        }

        if (!CSharpRefactor.IsUnusedName(method, change.Text))
        {
            return "Choose a valid local name unused in the method.";
        }

        var declarations = method.DescendantNodes().Where(node => node is VariableDeclaratorSyntax or ForEachStatementSyntax
            or SingleVariableDesignationSyntax or CatchDeclarationSyntax)
            .Select(node => model.GetDeclaredSymbol(node)).OfType<ILocalSymbol>()
            .Where(local => local.Name == change.Find).ToList();
        if (declarations is not [var local] || local.Locations is not [var location])
        {
            return $"Choose one unambiguous local named '{change.Find}' in '{change.Scope}'.";
        }

        var changes = new SourceChanges();
        changes.Add(tree, location.SourceSpan, change.Text);
        foreach (var name in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (name.Identifier.ValueText != change.Find)
            {
                continue;
            }

            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol == null)
            {
                return $"Review unresolved reference to '{change.Find}'.";
            }

            if (!SymbolEqualityComparer.Default.Equals(symbol, local))
            {
                continue;
            }

            if (name.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
                or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax }
                || name.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression.ToString() == "nameof"))
            {
                return "Review inferred names and nameof before renaming a local.";
            }

            changes.Replace(name.Identifier, change.Text);
        }

        var error = project.Change(changes);
        return error.Length > 0 ? error : BindingCheck.Verify(original, project, changes, [change.Find, change.Text]);
    }
}
