using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class SharedDependencyContext(
    CompilationSnapshot original,
    HashSet<INamedTypeSymbol> targets,
    SharedDependencyCalls factories)
{
    private const int MaximumSourceCharacters = 12_000;
    private const int MaximumConsumerCharacters = 4_000;
    private const int MaximumMethods = 4;
    private const int MaximumLines = 8;
    private const int MaximumLineLength = 180;

    private readonly SharedDependencyBrief _brief = new(targets);
    private readonly List<string> _consumers = [];
    private readonly List<string> _delegates = [];
    private int _methodCount;
    private int _remainingConsumerCharacters = MaximumConsumerCharacters;

    public List<string> Describe(
        RefactorProject project,
        string parameter,
        INamedTypeSymbol? generated,
        SharedDependencyTestUsage? usage)
    {
        var names = targets.SelectMany(type => type.GetMembers().OfType<IMethodSymbol>())
            .Where(method => !method.IsStatic && method.MethodKind == MethodKind.Ordinary)
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var tree in original.Compilation.SyntaxTrees)
        {
            var model = original.GetSemanticModel(tree);
            var methods = tree.GetRoot().DescendantNodes().OfType<BaseMethodDeclarationSyntax>();
            foreach (var method in methods)
            {
                Collect(method, model, names);
                usage?.Collect(method, model);
            }
        }

        var result = new List<string>
        {
            $"Use the shared parameter '{parameter}' in the target bodies.",
            $"Factory blocks: {factories.FactoryBlocks}. One instance per block, reused for all selected calls.",
        };
        AddFactories(result, project);

        if (_consumers.Count > 0)
        {
            result.Add("Calls to multiple targets. For final-result rules, separate intermediate work from the final check.");
            result.AddRange(_consumers);
        }

        if (_delegates.Count > 0)
        {
            result.Add("Method groups require the original signature, including parameter count.");
            result.AddRange(_delegates);
        }

        AddSources(result, project, generated);
        _brief.AppendTo(result);
        usage?.AppendTo(result);
        return result;
    }

    private void AddFactories(List<string> lines, RefactorProject project)
    {
        lines.Add("Planned factory calls (sample)");
        foreach (var statement in factories.PlannedStatements(project))
        {
            var path = RelativePath(statement);
            var line = SourceLine(statement);
            var text = statement.Span.Length <= MaximumLineLength ? statement.ToString() : Excerpt(line);
            lines.Add($"  {path}:{line.LineNumber + 1}  {text}");
        }
    }

    private void AddSources(List<string> lines, RefactorProject project, INamedTypeSymbol? generated)
    {
        var files = targets.Select(type => type.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath).ToList();
        if (generated != null)
        {
            var generatedPath = generated.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath;
            files.Insert(0, generatedPath);
        }

        // Never reopen files or cut an excerpt in the middle of a method
        var remaining = MaximumSourceCharacters;
        foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var current = project.Find(file);
            if (current == null)
            {
                continue;
            }

            var relative = Path.GetRelativePath(Environment.CurrentDirectory, file);
            var text = current.GetText();
            if (text.Length > remaining)
            {
                lines.Add($"Source omitted for {relative}. Use inspect for selected methods.");
                continue;
            }

            var source = text.ToString();
            lines.Add($"Complete source after wiring  {relative}");
            lines.Add(source);
            remaining -= text.Length;
        }
    }

    private void Collect(
        BaseMethodDeclarationSyntax method,
        SemanticModel model,
        HashSet<string> names)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        var calls = new List<InvocationExpressionSyntax>();
        foreach (var candidate in method.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            _brief.RecordUse(candidate, model);
            if (!names.Contains(candidate.Identifier.ValueText))
            {
                continue;
            }

            var access = candidate.Parent switch
            {
                MemberAccessExpressionSyntax direct when direct.Name == candidate => (ExpressionSyntax)direct,
                MemberBindingExpressionSyntax optional => optional,
                _ => null,
            };
            if (access == null)
            {
                continue;
            }

            if (model.GetSymbolInfo(access).Symbol is not IMethodSymbol { IsStatic: false } member
                || !targets.Contains(member.ContainingType))
            {
                continue;
            }

            if (access.Parent is InvocationExpressionSyntax call && call.Expression == access)
            {
                seen.Add(member.ContainingType);
                calls.Add(call);
                continue;
            }

            if (_delegates.Count < MaximumMethods && model.GetOperation(access) is IMethodReferenceOperation)
            {
                var entry = Location(access);
                _delegates.Add(entry);
            }
        }

        if (seen.Count == 1)
        {
            calls.ForEach(_brief.RecordCall);
        }

        if (seen.Count > 1 && _methodCount < MaximumMethods)
        {
            DescribeConsumer(method, model, calls);
            _methodCount++;
        }
    }

    private void DescribeConsumer(
        BaseMethodDeclarationSyntax method,
        SemanticModel model,
        List<InvocationExpressionSyntax> calls)
    {
        var path = RelativePath(method);
        var line = SourceLine(method);
        if (method.Span.Length <= _remainingConsumerCharacters)
        {
            var consumer = method.ToString();
            _consumers.Add($"Complete caller before wiring  {path}:{line.LineNumber + 1}");
            _consumers.Add(consumer);
            _remainingConsumerCharacters -= consumer.Length;
            return;
        }

        _consumers.Add($"Selected caller lines  {path}:{line.LineNumber + 1}");
        var selected = new SortedDictionary<int, TextLine>();
        foreach (var call in calls)
        {
            var current = SourceLine(call);
            selected[current.LineNumber] = current;

            // Include locals carrying an earlier result into a later call, without dumping the entire method
            foreach (var use in call.ArgumentList.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (model.GetSymbolInfo(use).Symbol is not ILocalSymbol { DeclaringSyntaxReferences: [var syntax] }
                    || syntax.SyntaxTree != method.SyntaxTree || syntax.Span.Start <= calls[0].SpanStart
                    || syntax.Span.Start >= call.SpanStart || syntax.GetSyntax() is not VariableDeclaratorSyntax { Initializer: { } value } local
                    || !UsesResult(value, model, calls))
                {
                    continue;
                }

                var declaration = SourceLine(local);
                selected[declaration.LineNumber] = declaration;
            }
        }

        foreach (var item in selected.Values.Take(MaximumLines))
        {
            var example = Excerpt(item);
            _consumers.Add($"    {item.LineNumber + 1}  {example}");
        }
    }

    private static bool UsesResult(
        EqualsValueClauseSyntax value,
        SemanticModel model,
        List<InvocationExpressionSyntax> calls)
    {
        foreach (var use in value.Value.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(use).Symbol is ILocalSymbol { DeclaringSyntaxReferences: [var syntax] }
                && syntax.SyntaxTree == value.SyntaxTree && calls.Any(call => syntax.Span.Contains(call.Span)))
            {
                return true;
            }
        }

        return false;
    }

    internal static string Location(SyntaxNode node)
    {
        var file = RelativePath(node);
        var line = SourceLine(node);
        var example = Excerpt(line);
        return $"  {file}:{line.LineNumber + 1}  {example}";
    }

    private static TextLine SourceLine(SyntaxNode node)
    {
        var text = node.SyntaxTree.GetText();
        return text.Lines.GetLineFromPosition(node.SpanStart);
    }

    private static string Excerpt(TextLine line)
    {
        var text = line.ToString().Trim();
        return text.Length <= MaximumLineLength ? text : text[..MaximumLineLength] + "...";
    }

    private static string RelativePath(SyntaxNode node)
    {
        return Path.GetRelativePath(Environment.CurrentDirectory, node.SyntaxTree.FilePath);
    }
}
