using System.Text;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal class MethodBatch(
    bool isVisualBasic,
    LiteralEdits literals,
    MethodSelection methods,
    EditedTree? file,
    string newline)
{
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
        var result = change.Operation switch
        {
            EditOperation.Body => CSharpMethod.ReplaceBody(source, change.Find, change.Text, newline, file),
            _ when change.HasPattern => Replace(source, [change]),
            _ => literals.Apply(source, change),
        };
        if (result.Error.Length > 0)
        {
            result.Error = $"{change.ChangeLabel(index)} {result.Error}";
        }

        return result;
    }

    private SourceEditContent Replace(string source, List<SourceChange> group)
    {
        var first = group[0];
        var comments = first.Operation == EditOperation.ReplaceComment;
        var parsed = comments ? SourceComments.Select(source, null, isVisualBasic) : Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var targets = methods.Select(root, group);
        if (!first.HasPattern && (targets.Count != group.Count || targets.Values.Distinct().Count() != group.Count))
        {
            return new SourceEditContent { Error = "Each selector must identify one method." };
        }

        var selectionError = MethodSelection.PatternError(first, targets.Count);
        if (selectionError != null)
        {
            return new SourceEditContent { Error = selectionError };
        }

        // Targets follow source order, so copy every unchanged region exactly once
        var output = new StringBuilder(source.Length);
        var shifts = new List<int>(targets.Count);
        var copied = 0;
        foreach (var target in targets)
        {
            var method = target.Key;
            if (!comments && method is MethodDeclarationSyntax { Body: null, ExpressionBody: null })
            {
                return new SourceEditContent { Error = $"Method {MethodSelection.Location(method)} has no body." };
            }

            if (literals.UnsafeInsertion(target.Value))
            {
                return new SourceEditContent { Error = "Use --replace to preserve multiline literal data." };
            }

            // Attached documentation lives in the declaration's leading trivia
            var span = comments ? method.FullSpan : MethodBody.GetSpan(method);
            var result = EditRegion(source, target.Value, method, span);
            if (result.Error.Length > 0)
            {
                return new SourceEditContent { Error = $"Method {MethodSelection.Location(method)} {result.Error}" };
            }

            output.Append(source, copied, span.Start - copied);
            output.Append(result.RemainingSource);
            copied = span.End;
            shifts.Add(output.Length - copied);
        }

        output.Append(source, copied, source.Length - copied);
        var updated = output.ToString();
        var error = comments ? SourceComments.ValidateUpdate(root, updated) : Verify(updated, targets, shifts);
        if (!string.IsNullOrEmpty(error))
        {
            return new SourceEditContent { Error = error };
        }

        if (first.HasPattern)
        {
            first.MatchedMethods = targets.Keys.Select(MethodSelection.Location).ToList();
        }

        return new SourceEditContent { RemainingSource = updated };
    }

    private SourceEditContent EditRegion(string source, SourceChange change, SyntaxNode method, TextSpan span)
    {
        if (change.Operation == EditOperation.Body && method is MethodDeclarationSyntax csharp)
        {
            return CSharpMethod.BodyReplacement(source, csharp, change.Find, change.Text, newline);
        }

        var body = source[span.Start..span.End];
        return change.Operation == EditOperation.ReplaceComment
            ? literals.ApplyInComments(source, change, method, body, span.Start)
            : literals.ApplyInBody(source, change, method, body, span.Start);
    }

    private SyntaxSelection<SyntaxNode> Parse(string source)
    {
        if (isVisualBasic)
        {
            return VisualBasicMethod.Parse(source);
        }

        var parsed = CSharpMethod.ParseForEdit(source, file);
        return new SyntaxSelection<SyntaxNode> { Node = parsed.Node, Error = parsed.Error };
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

        var revised = MethodSelection.Declarations(root).ToDictionary(method => method.SpanStart);
        for (var index = 0; index < targets.Count; index++)
        {
            var target = targets.GetAt(index);
            var original = target.Key;
            var shiftBefore = index == 0 ? 0 : shifts[index - 1];
            var start = original.SpanStart + shiftBefore;
            if (!revised.TryGetValue(start, out var method))
            {
                return "The change would cross the method boundary.";
            }

            var shiftAfter = shifts[index];
            var error = MethodBody.BoundaryError(original, method, shiftAfter) ?? literals.VerifyAnchors(method, target.Value);
            if (error != null)
            {
                return error;
            }
        }

        return null;
    }
}
