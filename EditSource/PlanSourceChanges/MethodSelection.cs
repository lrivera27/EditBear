using System.IO.Enumeration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal class MethodSelection(bool isVisualBasic)
{
    private readonly StringComparer _names = isVisualBasic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public int EndOfGroup(List<SourceChange> changes, int start, int end)
    {
        var operation = changes[start].Operation;
        var structural = operation is EditOperation.Rename or EditOperation.Body;
        if (!changes[start].IsLiteral && (isVisualBasic || !structural))
        {
            return start + 1;
        }

        if (start + 1 >= end || ExactSelector(changes[start], operation) is not { } first
            || ExactSelector(changes[start + 1], operation) is not { } second || first == second)
        {
            return start + 1;
        }

        // For a shared method name, group only selectors that use the same parts of the declaration.
        // A less specific selector can overlap an earlier change and must see the new text
        var selectors = new Dictionary<string, MethodSelector>(_names) { [first.Method] = first };
        var keys = new HashSet<string>(_names) { first.ExactKey };
        var next = start + 1;
        while (next < end && ExactSelector(changes[next], operation) is { } selector)
        {
            if (!selectors.TryAdd(selector.Method, selector) && !selector.UsesSameParts(selectors[selector.Method]))
            {
                break;
            }

            if (!keys.Add(selector.ExactKey))
            {
                break;
            }

            next++;
        }

        return next;
    }

    private static MethodSelector? SelectorFor(SourceChange change)
    {
        // --body takes its own exact method name, independent of --in
        return change.Operation == EditOperation.Body ? new MethodSelector(change.Find) : change.Selector;
    }

    private MethodSelector? ExactSelector(SourceChange change, EditOperation operation)
    {
        if (change.Operation != operation || SelectorFor(change) is not { HasPattern: false } selector)
        {
            return null;
        }

        // VB constructors have their own selection rules
        return isVisualBasic && _names.Equals(selector.Method, "New") ? null : selector;
    }

    public OrderedDictionary<SyntaxNode, SourceChange> Select(SyntaxNode root, List<SourceChange> group)
    {
        var pattern = group[0].HasPattern ? group[0] : null;
        var selectors = new Dictionary<string, MethodSelector>(_names);
        var requested = new Dictionary<string, SourceChange>(_names);
        foreach (var change in group)
        {
            if (SelectorFor(change) is { HasPattern: false } selector)
            {
                selectors.TryAdd(selector.Method, selector);
                requested.Add(selector.ExactKey, change);
            }
        }

        var targets = new OrderedDictionary<SyntaxNode, SourceChange>();
        var comments = group[0].Operation == EditOperation.ReplaceComment;
        foreach (var method in Declarations(root, comments))
        {
            var name = Name(method);
            if (pattern?.Selector is { } wildcard && MatchesPattern(method, name, wildcard))
            {
                targets.Add(method, pattern);
                continue;
            }

            if (!selectors.TryGetValue(name, out var selector) || Owner(method) is not { } owner)
            {
                continue;
            }

            var signature = selector.HasSignature ? Signature(method) : string.Empty;
            var key = selector.DeclarationKey(owner, signature);
            if (requested.TryGetValue(key, out var change))
            {
                targets.Add(method, change);
            }
        }

        return targets;
    }

    public static string? PatternError(SourceChange change, int count)
    {
        if (count == 0)
        {
            return $"No methods matched '{change.Scope}'.";
        }

        if (change.ExpectedMethods is int expected && count != expected)
        {
            var noun = expected == 1 ? "method" : "methods";
            return $"Expected {expected} {noun} matching '{change.Scope}' but found {count}.";
        }

        return null;
    }

    public static IEnumerable<SyntaxNode> Declarations(SyntaxNode root, bool comments = false)
    {
        if (root is CompilationUnitSyntax csharp)
        {
            return CSharpOutline.Declarations(csharp).OfType<MethodDeclarationSyntax>()
                .Where(method => method.Parent is TypeDeclarationSyntax);
        }

        return root.DescendantNodes(node => node is VB.CompilationUnitSyntax or VB.NamespaceBlockSyntax or VB.TypeBlockSyntax)
            .Where(node => node.Parent is VB.TypeBlockSyntax
                && (node is VB.MethodBlockSyntax || comments && node is VB.MethodStatementSyntax));
    }

    private static VB.MethodStatementSyntax VisualBasicDeclaration(SyntaxNode method)
    {
        return method is VB.MethodBlockSyntax block ? block.SubOrFunctionStatement : (VB.MethodStatementSyntax)method;
    }

    private static string Name(SyntaxNode method)
    {
        return method is MethodDeclarationSyntax csharp
            ? csharp.Identifier.ValueText
            : VisualBasicDeclaration(method).Identifier.ValueText;
    }

    public static string Location(SyntaxNode method)
    {
        var line = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        var name = Name(method);
        return $"{name}:{line}";
    }

    private static string? Owner(SyntaxNode method)
    {
        return method.Parent is TypeDeclarationSyntax type
            ? type.Identifier.ValueText
            : (method.Parent as VB.TypeBlockSyntax)?.BlockStatement.Identifier.ValueText;
    }

    private static string Signature(SyntaxNode method)
    {
        if (method is MethodDeclarationSyntax csharp)
        {
            return CSharpMethod.Signature(csharp);
        }

        var declaration = VisualBasicDeclaration(method);
        return VisualBasicMethod.Signature(declaration);
    }

    private bool MatchesPattern(SyntaxNode method, string name, MethodSelector selector)
    {
        var owner = Owner(method);
        if (owner == null || selector.Owner != null && !_names.Equals(owner, selector.Owner))
        {
            return false;
        }

        if (!FileSystemName.MatchesSimpleExpression(selector.Method, name, ignoreCase: isVisualBasic))
        {
            return false;
        }

        if (!selector.HasSignature)
        {
            return true;
        }

        var signature = Signature(method);
        return selector.MatchesSignature(signature, ignoreCase: isVisualBasic);
    }
}
