using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactor;

internal class SharedDependencyBrief
{
    private const int MaximumUses = 12;
    private const int MaximumCallers = 8;
    private const int MaximumHelperCharacters = 1_200;

    private readonly HashSet<ITypeSymbol> _results = new(SymbolEqualityComparer.Default);
    private readonly HashSet<string> _members = new(StringComparer.Ordinal);
    private readonly List<string> _uses = [];
    private readonly List<string> _callers = [];
    private readonly Dictionary<IMethodSymbol, HashSet<InvocationExpressionSyntax>> _helpers = new(SymbolEqualityComparer.Default);

    public SharedDependencyBrief(HashSet<INamedTypeSymbol> targets)
    {
        foreach (var type in targets)
        {
            foreach (var method in type.GetMembers().OfType<IMethodSymbol>().Where(IsEntry))
            {
                var result = method.ReturnType;
                if (result.DeclaringSyntaxReferences.IsEmpty || !_results.Add(result))
                {
                    continue;
                }

                var names = result.GetMembers().Where(member => member is IPropertySymbol or IFieldSymbol)
                    .Select(member => member.Name);
                _members.UnionWith(names);
            }
        }
    }

    public void RecordCall(InvocationExpressionSyntax call)
    {
        if (_callers.Count < MaximumCallers)
        {
            AddLine(_callers, call);
        }
    }

    public void RecordUse(SimpleNameSyntax name, SemanticModel model)
    {
        if (_uses.Count >= MaximumUses || !_members.Contains(name.Identifier.ValueText)
            || name.Parent is not MemberAccessExpressionSyntax access || access.Name != name
            || access.FirstAncestorOrSelf<ArgumentSyntax>()?.Parent?.Parent is not InvocationExpressionSyntax call
            || call.Parent is not EqualsValueClauseSyntax)
        {
            return;
        }

        // Match the result symbol, not unrelated types with the same property name
        var member = model.GetSymbolInfo(access).Symbol;
        if (member is not (IPropertySymbol or IFieldSymbol) || member.IsStatic || !_results.Contains(member.ContainingType))
        {
            return;
        }

        AddLine(_uses, call);
        RecordHelper(call, model);
        if (_uses.Count < MaximumUses && call.Expression is MemberAccessExpressionSyntax invoked
            && model.GetSymbolInfo(invoked.Expression).Symbol is IFieldSymbol { DeclaringSyntaxReferences: [var field] }
            && field.GetSyntax() is VariableDeclaratorSyntax { Initializer: not null } declaration)
        {
            AddLine(_uses, declaration);
        }
    }

    public void AppendTo(List<string> lines)
    {
        if (_callers.Count > 0)
        {
            lines.Add("Other calls before wiring");
            lines.AddRange(_callers);
        }

        if (_uses.Count > 0)
        {
            lines.Add("Operations on result types before wiring (selected initializers)");
            lines.AddRange(_uses);
            AppendHelpers(lines);
        }
    }

    private void RecordHelper(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol { IsStatic: true, DeclaringSyntaxReferences: [var syntax] } method
            || syntax.Span.Length > MaximumHelperCharacters)
        {
            return;
        }

        if (!_helpers.TryGetValue(method, out var calls))
        {
            calls = [];
            _helpers.Add(method, calls);
        }

        calls.Add(call);
    }

    private void AppendHelpers(List<string> lines)
    {
        // Include the implementation once when several sites share a conversion
        var remaining = MaximumHelperCharacters;
        foreach (var item in _helpers.Where(pair => pair.Value.Count > 1))
        {
            var syntax = item.Key.DeclaringSyntaxReferences.Single();
            if (syntax.Span.Length > remaining)
            {
                continue;
            }

            var path = Path.GetRelativePath(Environment.CurrentDirectory, syntax.SyntaxTree.FilePath);
            var source = syntax.GetSyntax().ToString();
            lines.Add($"Repeated helper before wiring  {path}");
            lines.Add(source);
            remaining -= source.Length;
        }
    }

    private static bool IsEntry(IMethodSymbol method)
    {
        return method.MethodKind == MethodKind.Ordinary && !method.IsStatic && method.DeclaredAccessibility != Accessibility.Private;
    }

    private static void AddLine(List<string> lines, SyntaxNode node)
    {
        var entry = SharedDependencyContext.Location(node);
        if (!lines.Contains(entry))
        {
            lines.Add(entry);
        }
    }
}
