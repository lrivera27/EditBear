using System.IO.Enumeration;
using System.Text;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.EditSource;

internal class MethodBatch(bool isVisualBasic, LiteralEdits literals)
{
    private readonly StringComparer _names = isVisualBasic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public int EndOfGroup(List<SourceChange> changes, int start, int end)
    {
        if (start + 1 >= end || ExactName(changes[start]) is not { } first || ExactName(changes[start + 1]) == null)
        {
            return start + 1;
        }

        // A second change to the same method must see the first change
        var names = new HashSet<string>(_names) { first };
        var next = start + 1;
        while (next < end && ExactName(changes[next]) is { } name && names.Add(name))
        {
            next++;
        }

        return next;
    }

    private string? ExactName(SourceChange change)
    {
        if (change.Operation != EditOperation.Replace || change.Selector is not { HasPattern: false } selector)
        {
            return null;
        }

        // VB constructors have their own selection rules
        return isVisualBasic && _names.Equals(selector.Method, "New") ? null : selector.Method;
    }

    public SourceEditContent Apply(string source, List<SourceChange> changes, int start, int end)
    {
        if (end == start + 1)
        {
            return ApplyOne(source, changes[start], start);
        }

        var group = changes[start..end];
        var combined = Replace(source, group);
        if (combined.Error.Length == 0)
        {
            return combined;
        }

        // Replay in command order for exact diagnostics, keeping valid ranges together
        var middle = start + (end - start) / 2;
        var earlier = Apply(source, changes, start, middle);
        if (earlier.Error.Length > 0)
        {
            return earlier;
        }

        return Apply(earlier.RemainingSource, changes, middle, end);
    }

    private SourceEditContent ApplyOne(string source, SourceChange change, int index)
    {
        var result = change.HasPattern ? Replace(source, [change]) : literals.Apply(source, change);
        if (result.Error.Length > 0)
        {
            result.Error = $"{change.ChangeLabel(index)} {result.Error}";
        }

        return result;
    }

    private SourceEditContent Replace(string source, List<SourceChange> group)
    {
        var parsed = Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var first = group[0];
        var targets = Select(root, group);
        if (!first.HasPattern && (targets.Count != group.Count || targets.Values.Distinct().Count() != group.Count))
        {
            return new SourceEditContent { Error = "Each selector must identify one method." };
        }

        if (targets.Count == 0)
        {
            return new SourceEditContent { Error = $"No methods matched '{first.Scope}'." };
        }

        if (first.ExpectedMethods is int expected && targets.Count != expected)
        {
            var noun = expected == 1 ? "method" : "methods";
            return new SourceEditContent { Error = $"Expected {expected} {noun} matching '{first.Scope}' but found {targets.Count}." };
        }

        // Targets follow source order, so copy every unchanged region exactly once
        var output = new StringBuilder(source.Length);
        var shifts = new List<int>(targets.Count);
        var copied = 0;
        foreach (var target in targets)
        {
            var method = target.Key;
            if (method is MethodDeclarationSyntax { Body: null, ExpressionBody: null })
            {
                return new SourceEditContent { Error = $"Method {Location(method)} has no body." };
            }

            var span = MethodBody.GetSpan(method);
            var body = source[span.Start..span.End];
            var result = literals.ApplyInBody(source, target.Value, method, body, span.Start);
            if (result.Error.Length > 0)
            {
                return new SourceEditContent { Error = $"Method {Location(method)} {result.Error}" };
            }

            output.Append(source, copied, span.Start - copied);
            output.Append(result.RemainingSource);
            copied = span.End;
            shifts.Add(output.Length - copied);
        }

        output.Append(source, copied, source.Length - copied);
        var updated = output.ToString();
        var error = Verify(updated, targets, shifts);
        if (error != null)
        {
            return new SourceEditContent { Error = error };
        }

        if (first.HasPattern)
        {
            first.MatchedMethods = targets.Keys.Select(Location).ToList();
        }

        return new SourceEditContent { RemainingSource = updated };
    }

    private OrderedDictionary<SyntaxNode, SourceChange> Select(SyntaxNode root, List<SourceChange> group)
    {
        var pattern = group[0].HasPattern ? group[0] : null;
        var requested = new Dictionary<string, SourceChange>(_names);
        foreach (var change in group)
        {
            if (change.Selector is { HasPattern: false } selector)
            {
                requested.Add(selector.Method, change);
            }
        }

        var targets = new OrderedDictionary<SyntaxNode, SourceChange>();
        foreach (var method in Declarations(root))
        {
            var name = Name(method);
            var change = pattern ?? requested.GetValueOrDefault(name);
            if (change?.Selector is not { } selector || !Matches(method, name, selector))
            {
                continue;
            }

            targets.Add(method, change);
        }

        return targets;
    }

    private SyntaxSelection<SyntaxNode> Parse(string source)
    {
        if (isVisualBasic)
        {
            return VisualBasicMethod.Parse(source);
        }

        var parsed = CSharpMethod.ParseForEdit(source);
        return new SyntaxSelection<SyntaxNode> { Node = parsed.Node, Error = parsed.Error };
    }

    private static IEnumerable<SyntaxNode> Declarations(SyntaxNode root)
    {
        if (root is CompilationUnitSyntax csharp)
        {
            return CSharpOutline.Declarations(csharp).OfType<MethodDeclarationSyntax>()
                .Where(method => method.Parent is TypeDeclarationSyntax);
        }

        return root.DescendantNodes(node => node is VB.CompilationUnitSyntax or VB.NamespaceBlockSyntax or VB.TypeBlockSyntax)
            .OfType<VB.MethodBlockSyntax>().Where(method => method.Parent is VB.TypeBlockSyntax);
    }

    private static string Name(SyntaxNode method)
    {
        return method is MethodDeclarationSyntax csharp
            ? csharp.Identifier.ValueText
            : ((VB.MethodBlockSyntax)method).SubOrFunctionStatement.Identifier.ValueText;
    }

    private static string Location(SyntaxNode method)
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

        var signature = method is MethodDeclarationSyntax csharp
            ? CSharpMethod.Signature(csharp)
            : VisualBasicMethod.Signature(((VB.MethodBlockSyntax)method).SubOrFunctionStatement);
        return selector.MatchesSignature(signature, isVisualBasic);
    }

    private string? Verify(
        string updated,
        OrderedDictionary<SyntaxNode, SourceChange> targets,
        List<int> shifts)
    {
        var parsed = Parse(updated);
        if (parsed.Node is not { } root)
        {
            return parsed.Error;
        }

        var revised = Declarations(root).ToDictionary(method => method.SpanStart);
        for (var index = 0; index < targets.Count; index++)
        {
            var original = targets.GetAt(index).Key;
            var shiftBefore = index == 0 ? 0 : shifts[index - 1];
            var start = original.SpanStart + shiftBefore;
            if (!revised.TryGetValue(start, out var method))
            {
                return "The change would cross the method boundary.";
            }

            var shiftAfter = shifts[index];
            var error = MethodBody.BoundaryError(original, method, shiftAfter);
            if (error != null)
            {
                return error;
            }
        }

        return null;
    }
}
