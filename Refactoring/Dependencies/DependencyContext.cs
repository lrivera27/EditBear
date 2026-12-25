using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DependencyContext
{
    private const int SourceLimit = 12000;
    private const int CallerLimit = 1600;
    private const int HelperLimit = 1200;
    private const int FactoryCount = 8;
    private const int ResultCount = 12;

    public void Append(RefactoringPlan plan, DependencyRequest request)
    {
        var blocks = request.Statements.Select(s => s.Parent).Distinct().Count();
        plan.Messages.Add($"Use the shared parameter '{request.Name}'. Factory blocks: {blocks}");
        var remaining = SourceLimit;
        var trees = request.Targets.Values.Select(node => node.SyntaxTree).Distinct().Concat(plan.Created);
        foreach (var tree in trees)
        {
            var source = Updated(plan, tree).ToString();
            var path = Path.GetRelativePath(plan.Root, tree.FilePath);
            if (source.Length > remaining)
            {
                plan.Messages.Add($"Source omitted for {path}");
                continue;
            }

            remaining -= source.Length;
            plan.Messages.Add(path + Environment.NewLine + source);
        }

        foreach (var statement in request.Statements.Take(FactoryCount))
        {
            var tree = Updated(plan, statement.SyntaxTree);
            var start = plan.Position(statement.SyntaxTree, statement.SpanStart);
            var current = tree.GetRoot().FindToken(start).Parent?.FirstAncestorOrSelf<StatementSyntax>();
            var line = tree.GetText().Lines.GetLineFromPosition(start).LineNumber + 1;
            var path = Path.GetRelativePath(plan.Root, tree.FilePath);
            plan.Messages.Add($"{path}:{line}  {current}");
        }

        var results = request.Targets.Keys.SelectMany(t => t.GetMembers().OfType<IMethodSymbol>())
            .Where(m => !m.ReturnsVoid && m.ReturnType.SpecialType == SpecialType.None)
            .Select(m => m.ReturnType).ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
        var samples = new HashSet<StatementSyntax>();
        var helpers = new List<IMethodSymbol>();
        var calls = 0;
        foreach (var tree in plan.Compilation.SyntaxTrees)
        {
            var model = plan.Model(tree);
            foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var names = method.DescendantNodes().OfType<SimpleNameSyntax>();
                var related = new List<SimpleNameSyntax>();
                foreach (var name in names)
                {
                    var symbol = model.GetSymbolInfo(name).Symbol;
                    if (symbol is IMethodSymbol m && request.Targets.ContainsKey(m.ContainingType))
                    {
                        related.Add(name);
                        continue;
                    }

                    if (symbol?.ContainingType == null || !results.Contains(symbol.ContainingType) || samples.Count >= ResultCount ||
                        name.FirstAncestorOrSelf<StatementSyntax>() is not StatementSyntax statement || !samples.Add(statement))
                    {
                        continue;
                    }

                    Result(plan, model, statement, helpers);
                }

                if (related.Count > 0 && calls++ < FactoryCount)
                {
                    Caller(plan, method, related);
                }
            }
        }

        var budget = HelperLimit;
        foreach (var helper in helpers.GroupBy(m => m, SymbolEqualityComparer.Default).Where(g => g.Count() > 1))
        {
            var text = helper.Key?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax().ToString();
            if (text != null && text.Length <= budget)
            {
                budget -= text.Length;
                plan.Messages.Add(text);
            }
        }
    }

    private SyntaxTree Updated(RefactoringPlan plan, SyntaxTree tree)
    {
        if (!plan.Edits.TryGetValue(tree, out var edits))
        {
            return tree;
        }

        var ordered = edits.OrderBy(e => e.Span.Start).ThenBy(e => e.Span.Length);
        var text = tree.GetText().WithChanges(ordered);
        return tree.WithChangedText(text);
    }

    private void Caller(RefactoringPlan plan, MethodDeclarationSyntax method, List<SimpleNameSyntax> related)
    {
        var path = Path.GetRelativePath(plan.Root, method.SyntaxTree.FilePath);
        if (method.Span.Length <= CallerLimit && related.Count > 1)
        {
            plan.Messages.Add($"Complete caller {path}{Environment.NewLine}{method}");
            return;
        }

        plan.Messages.Add($"Selected caller lines {path}");
        foreach (var statement in related.Select(n => n.FirstAncestorOrSelf<StatementSyntax>()).OfType<StatementSyntax>())
        {
            var names = statement.DescendantNodes().OfType<IdentifierNameSyntax>().Select(n => n.Identifier.ValueText).ToHashSet();
            foreach (var local in method.DescendantNodes().OfType<LocalDeclarationStatementSyntax>()
                .Where(s => s.Declaration.Variables.Any(v => names.Contains(v.Identifier.ValueText)) && s.Span.Length <= CallerLimit))
            {
                plan.Messages.Add(local.ToString());
            }

            if (statement.Span.Length <= CallerLimit)
            {
                plan.Messages.Add(statement.ToString());
            }
        }
    }

    private void Result(RefactoringPlan plan, SemanticModel model, StatementSyntax statement, List<IMethodSymbol> helpers)
    {
        if (statement.Span.Length > CallerLimit)
        {
            return;
        }

        plan.Messages.Add(statement.ToString());
        foreach (var name in statement.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol is IMethodSymbol { IsStatic: true } method)
            {
                helpers.Add(method);
                continue;
            }

            if (symbol is IFieldSymbol field && field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax().Parent?.Parent is FieldDeclarationSyntax declaration &&
                declaration.Span.Length < CallerLimit)
            {
                plan.Messages.Add(declaration.ToString());
            }
        }
    }
}
