using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ReadDependencyContextUseCase : IUseCase<ReadDependencyContextRequest, ReadDependencyContextResult>
{
    private const int CallerLimit = 1600;
    private const int HelperLimit = 1200;
    private const int CallerCount = 8;
    private const int ResultCount = 12;

    public Result<ReadDependencyContextResult> Execute(ReadDependencyContextRequest request)
    {
        // Avoid scanning the original compilation unless context was requested
        if (request.Project is not { } project)
            return new Result<ReadDependencyContextResult>.Success(new ReadDependencyContextResult());

        // Find callers and sample statements that consume the selected return types
        var results = ResultTypes(request.Targets);
        var examples = Examples(project, request.Targets, results);

        // Keep source paths and original callers relative to the same root
        var context = new ReadDependencyContextResult { SourceRoot = project.Root, Examples = examples };

        return new Result<ReadDependencyContextResult>.Success(context);
    }

    private List<string> Examples(
        RefactoringProject project,
        ICollection<INamedTypeSymbol> targets,
        HashSet<ISymbol> results)
    {
        var lines = new List<string>();
        var helpers = new List<IMethodSymbol>();
        var remaining = ResultCount;
        var calls = 0;
        var methods = project.Compilation.SyntaxTrees.SelectMany(tree => tree
            .GetRoot()
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>());

        foreach (var method in methods)
        {
            var model = project.Model(method.SyntaxTree);
            var references = References(model, method, targets, results, remaining);
            remaining -= references.SampleCount;
            lines.AddRange(references.Samples);
            helpers.AddRange(references.Helpers);

            if (references.Calls.Count == 0 || calls >= CallerCount)
                continue;

            var caller = Caller(project.Root, method, references.Calls);
            lines.AddRange(caller);
            calls++;
        }

        var repeated = RepeatedHelpers(helpers);
        lines.AddRange(repeated);

        return lines;
    }

    private HashSet<ISymbol> ResultTypes(ICollection<INamedTypeSymbol> targets)
    {
        return targets
            .SelectMany(target => target
                .GetMembers()
                .OfType<IMethodSymbol>())
            .Where(method => !method.ReturnsVoid && method.ReturnType.SpecialType == SpecialType.None)
            .Select(method => method.ReturnType)
            .ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
    }

    private DependencyReferences References(
        SemanticModel model,
        MethodDeclarationSyntax method,
        ICollection<INamedTypeSymbol> targets,
        HashSet<ISymbol> results,
        int remaining)
    {
        var names = method
            .DescendantNodes()
            .OfType<SimpleNameSyntax>();
        var calls = new List<SimpleNameSyntax>();
        var statements = new HashSet<StatementSyntax>();
        var samples = new List<string>();
        var helpers = new List<IMethodSymbol>();

        foreach (var name in names)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            if (symbol is IMethodSymbol member && targets.Contains(member.ContainingType))
            {
                calls.Add(name);

                continue;
            }

            if (symbol?.ContainingType == null || !results.Contains(symbol.ContainingType) || statements.Count >= remaining)
                continue;

            if (name.FirstAncestorOrSelf<StatementSyntax>() is not { } statement || !statements.Add(statement))
                continue;

            if (statement.Span.Length > CallerLimit)
                continue;

            samples.Add(statement.ToString());
            var symbols = ReferencedSymbols(model, statement);
            var fields = FieldDeclarations(symbols);
            samples.AddRange(fields);
            var staticMethods = symbols
                .OfType<IMethodSymbol>()
                .Where(helper => helper.IsStatic);
            helpers.AddRange(staticMethods);
        }

        return new DependencyReferences
        {
            Calls = calls,
            Samples = samples,
            SampleCount = statements.Count,
            Helpers = helpers
        };
    }

    private List<ISymbol> ReferencedSymbols(SemanticModel model, StatementSyntax statement)
    {
        return statement
            .DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Select(name => model.GetSymbolInfo(name).Symbol)
            .OfType<ISymbol>()
            .ToList();
    }

    private IEnumerable<string> FieldDeclarations(List<ISymbol> symbols)
    {
        foreach (var field in symbols.OfType<IFieldSymbol>())
        {
            var node = field.DeclaringSyntaxReferences
                .FirstOrDefault()
                ?.GetSyntax();

            if (node?.Parent?.Parent is FieldDeclarationSyntax declaration && declaration.Span.Length < CallerLimit)
                yield return declaration.ToString();
        }
    }

    private List<string> Caller(string root, MethodDeclarationSyntax method, List<SimpleNameSyntax> related)
    {
        var path = Path.GetRelativePath(root, method.SyntaxTree.FilePath);

        if (method.Span.Length <= CallerLimit && related.Count > 1)
            return [$"Complete caller {path}{Environment.NewLine}{method}"];

        var lines = new List<string> { $"Selected caller lines {path}" };

        var statements = related
            .Select(name => name.FirstAncestorOrSelf<StatementSyntax>())
            .OfType<StatementSyntax>();

        foreach (var statement in statements)
        {
            var names = statement
                .DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Select(name => name.Identifier.ValueText)
                .ToHashSet();
            var locals = method
                .DescendantNodes()
                .OfType<LocalDeclarationStatementSyntax>()
                .Where(local => local.Declaration.Variables.Any(variable => names.Contains(variable.Identifier.ValueText)))
                .Where(local => local.Span.Length <= CallerLimit)
                .Select(local => local.ToString());
            lines.AddRange(locals);

            if (statement.Span.Length <= CallerLimit)
                lines.Add(statement.ToString());
        }

        return lines;
    }

    private IEnumerable<string> RepeatedHelpers(List<IMethodSymbol> helpers)
    {
        var budget = HelperLimit;
        var repeated = helpers
            .GroupBy(method => method, SymbolEqualityComparer.Default)
            .Where(group => group.Count() > 1);

        foreach (var helper in repeated)
        {
            var text = helper.Key?.DeclaringSyntaxReferences
                .FirstOrDefault()
                ?.GetSyntax()
                .ToString();

            if (text == null || text.Length > budget)
                continue;

            budget -= text.Length;

            yield return text;
        }
    }
}
