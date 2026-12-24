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

        if (start + 1 >= end || ExactName(changes[start], operation) is not { } first
            || ExactName(changes[start + 1], operation) == null)
        {
            return start + 1;
        }

        // A second change to the same method must see the first change
        var names = new HashSet<string>(_names) { first };
        var next = start + 1;
        while (next < end && ExactName(changes[next], operation) is { } name && names.Add(name))
        {
            next++;
        }

        return next;
    }

    private static MethodSelector? SelectorFor(SourceChange change)
    {
        // --body takes its own exact method name, independent of --in
        return change.Operation == EditOperation.Body ? new MethodSelector(change.Find) : change.Selector;
    }

    private string? ExactName(SourceChange change, EditOperation operation)
    {
        if (change.Operation != operation || SelectorFor(change) is not { HasPattern: false } selector)
        {
            return null;
        }

        // VB constructors have their own selection rules
        return isVisualBasic && _names.Equals(selector.Method, "New") ? null : selector.Method;
    }

    public OrderedDictionary<SyntaxNode, SourceChange> Select(SyntaxNode root, List<SourceChange> group)
    {
        var pattern = group[0].HasPattern ? group[0] : null;
        var requested = new Dictionary<string, SourceChange>(_names);
        foreach (var change in group)
        {
            if (SelectorFor(change) is { HasPattern: false } selector)
            {
                requested.Add(selector.Method, change);
            }
        }

        var targets = new OrderedDictionary<SyntaxNode, SourceChange>();
        var comments = group[0].Operation == EditOperation.ReplaceComment;
        foreach (var method in Declarations(root, comments))
        {
            var name = Name(method);
            var change = pattern ?? requested.GetValueOrDefault(name);
            if (change == null || SelectorFor(change) is not { } selector || !Matches(method, name, selector))
            {
                continue;
            }

            targets.Add(method, change);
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

    private bool Matches(SyntaxNode method, string name, MethodSelector selector)
    {
        var owner = method.Parent is TypeDeclarationSyntax type
            ? type.Identifier.ValueText
            : (method.Parent as VB.TypeBlockSyntax)?.BlockStatement.Identifier.ValueText;
        if (owner == null || selector.Owner != null && !_names.Equals(owner, selector.Owner))
        {
            return false;
        }

        if (selector.HasPattern && !FileSystemName.MatchesSimpleExpression(selector.Method, name, ignoreCase: isVisualBasic))
        {
            return false;
        }

        if (!selector.HasSignature)
        {
            return true;
        }

        if (method is MethodDeclarationSyntax csharp)
        {
            return CSharpMethod.MatchesSignature(selector, csharp);
        }

        var declaration = VisualBasicDeclaration(method);
        var signature = VisualBasicMethod.Signature(declaration);
        return selector.MatchesSignature(signature, ignoreCase: true);
    }
}
