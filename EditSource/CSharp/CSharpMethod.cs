using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal class CSharpMethod
{
    // Scoped edits can reuse the previous validation only for that exact text and selector
    private string? _verifiedSource;
    private string? _verifiedName;
    private SyntaxSelection<MethodDeclarationSyntax>? _verifiedMethod;

    internal static SyntaxSelection<CompilationUnitSyntax> Parse(string source, bool forInspection = false)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var syntaxError = root.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (syntaxError is not null)
        {
            return new SyntaxSelection<CompilationUnitSyntax> { Error = $"Fix the C# syntax error first. {syntaxError}" };
        }

        // Roslyn only sees active declarations, so edits cannot validate every branch
        if (root.ContainsDirectives && !forInspection)
        {
            return new SyntaxSelection<CompilationUnitSyntax> { Error = "Choose a C# file without preprocessor directives." };
        }

        return new SyntaxSelection<CompilationUnitSyntax> { Node = root };
    }

    internal static SyntaxSelection<MethodDeclarationSyntax> Find(string source, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new SyntaxSelection<MethodDeclarationSyntax> { Error = MethodSelector.MissingName };
        }

        var parsed = Parse(source);
        return parsed.Node is { } root
            ? Find(root, name)
            : new SyntaxSelection<MethodDeclarationSyntax> { Error = parsed.Error };
    }

    internal static SyntaxSelection<MethodDeclarationSyntax> Find(
        CompilationUnitSyntax root,
        string name,
        bool requireBody = true)
    {
        var selector = new MethodSelector(name);
        var candidates = CSharpOutline.Declarations(root).OfType<MethodDeclarationSyntax>()
            .Where(candidate => candidate.Parent is TypeDeclarationSyntax owner
                && selector.MatchesName(owner.Identifier.ValueText, candidate.Identifier.ValueText));
        var matches = candidates
            .Where(candidate => MatchesSignature(selector, candidate))
            .Take(2)
            .ToList();
        if (matches.Count == 0)
        {
            var alternatives = selector.HasSignature ? candidates.Select(QualifiedName) : [];
            var hint = MethodSelector.Suggestions(alternatives, MethodSelector.OutlineHint);
            var error = $"Could not find a method named '{name}'." + hint;

            if (root.ContainsDirectives && root.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia)))
            {
                error += " Inspection skips inactive branches and uses no project preprocessor symbols.";
            }

            return new SyntaxSelection<MethodDeclarationSyntax> { Error = error };
        }

        if (matches.Count > 1)
        {
            var first = QualifiedName(matches[0]);
            var second = QualifiedName(matches[1]);
            var error = first == second
                ? $"'{name}' is ambiguous even with parameter types. Inspect the file and use an exact edit."
                : $"'{name}' is ambiguous. Try '{first}' or '{second}'.";
            return new SyntaxSelection<MethodDeclarationSyntax> { Error = error };
        }

        if (requireBody && matches[0] is { Body: null, ExpressionBody: null })
        {
            return new SyntaxSelection<MethodDeclarationSyntax> { Error = $"Method '{name}' has no body." };
        }

        return new SyntaxSelection<MethodDeclarationSyntax> { Node = matches[0] };
    }

    private static string QualifiedName(MethodDeclarationSyntax method)
    {
        var owner = (TypeDeclarationSyntax)method.Parent!;
        return $"{owner.Identifier.ValueText}.{method.Identifier.ValueText}{Signature(method)}";
    }

    internal static bool MatchesSignature(MethodSelector selector, MethodDeclarationSyntax method)
    {
        if (!selector.HasSignature)
        {
            return true;
        }

        var signature = Signature(method);
        return selector.MatchesSignature(signature);
    }

    internal static string Signature(MethodDeclarationSyntax method)
    {
        var types = method.ParameterList.Parameters.Select(parameter =>
        {
            var modifiers = parameter.Modifiers
                .Where(token => token.Kind() is SyntaxKind.RefKeyword or SyntaxKind.InKeyword or SyntaxKind.OutKeyword or SyntaxKind.ReadOnlyKeyword)
                .Select(token => token.Text);
            var type = parameter.Type?.ToString() ?? parameter.ToString();
            var parts = modifiers.Append(type);
            return string.Join(" ", parts);
        });
        return $"({string.Join(", ", types)})";
    }

    internal SourceEditContent Scope(
        string source,
        string name,
        Func<string, int, Func<TextSpan, bool>, SourceEditContent> edit)
    {
        var sameScope = ReferenceEquals(source, _verifiedSource) && name == _verifiedName;
        var lookup = sameScope && _verifiedMethod != null
            ? _verifiedMethod
            : Find(source, name);
        if (lookup.Node is not { } method)
        {
            return new SourceEditContent { Error = lookup.Error };
        }

        var start = method.Body?.OpenBraceToken.Span.End ?? method.ExpressionBody!.Expression.SpanStart;
        var end = method.Body?.CloseBraceToken.SpanStart ?? method.ExpressionBody!.Expression.Span.End;
        var result = edit(source[start..end], start, match =>
        {
            var sourceSpan = new TextSpan(start + match.Start, match.Length);
            return IsCode(method, sourceSpan);
        });
        if (result.Error.Length > 0)
        {
            return result;
        }

        // Keep the original closing brace or semicolon at the end of the same declaration
        var prefix = source.AsSpan(0, start);
        var suffix = source.AsSpan(end);
        var edited = string.Concat(prefix, result.RemainingSource, suffix);
        var revised = Find(edited, name);
        if (revised.Node is not { } updated)
        {
            return new SourceEditContent { Error = revised.Error };
        }

        if (updated.Span.End != method.Span.End + edited.Length - source.Length)
        {
            return new SourceEditContent { Error = "The change would cross the method boundary." };
        }

        _verifiedSource = edited;
        _verifiedName = name;
        _verifiedMethod = revised;
        return new SourceEditContent { RemainingSource = edited };
    }

    private static bool IsCode(MethodDeclarationSyntax method, TextSpan span)
    {
        // Most edits replace a complete identifier or literal
        var first = method.FindToken(span.Start);
        if (first.Span == span)
        {
            return first.Parent is not InterpolatedStringTextSyntax;
        }

        if (method.DescendantTrivia(span).Any(trivia => span.OverlapsWith(trivia.Span)
            && trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia))
        {
            return false;
        }

        // A quoted literal can be replaced as a unit. Its contents alone are not code.
        foreach (var token in method.DescendantTokens(span))
        {
            if (span.OverlapsWith(token.Span) && (token.Parent is InterpolatedStringTextSyntax
                || token.Parent is LiteralExpressionSyntax && token.Value is string or char && !span.Contains(token.Span)))
            {
                return false;
            }
        }

        return true;
    }

    internal static SourceEditContent ReplaceBody(string source, string name, string text, string newline)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SourceEditContent { Error = "Supply a nonblank method body." };
        }

        var lookup = Find(source, name);
        if (lookup.Node is not { } method)
        {
            return new SourceEditContent { Error = lookup.Error };
        }

        var replacement = text.Trim().ReplaceLineEndings(newline);
        var body = method.Body;
        var start = body?.OpenBraceToken.Span.End ?? method.ExpressionBody!.Expression.SpanStart;
        var end = body?.CloseBraceToken.SpanStart ?? method.ExpressionBody!.Expression.Span.End;
        if (body is not null)
        {
            replacement = FormatStatements(body, replacement, newline);
        }

        // Parse in the original signature and require the original closing brace or semicolon
        var declaration = source[method.SpanStart..start] + replacement + source[end..method.Span.End];
        if (SyntaxFactory.ParseMemberDeclaration(declaration, consumeFullText: true) is not MethodDeclarationSyntax edited
            || edited.Span.End != declaration.Length
            || (body is null && edited.ExpressionBody?.Expression.ToString() != replacement)
            || edited.ContainsDiagnostics || edited.ContainsDirectives
            || edited.Body?.Statements is [] or [BlockSyntax])
        {
            var expected = body is null ? "an expression without a semicolon" : "statements without outer braces";
            return new SourceEditContent { Error = $"Supply {expected} for method '{name}'." };
        }

        // Formatting line breaks inside a literal can change the value even if compilation succeeds
        if (replacement.Contains(newline) && edited.DescendantTokens().Any(token => token.Text.Contains(newline)))
        {
            return new SourceEditContent { Error = "Use an exact replacement for multiline string literals." };
        }

        var prefix = source.AsSpan(0, start);
        var suffix = source.AsSpan(end);
        return new SourceEditContent { RemainingSource = string.Concat(prefix, replacement, suffix) };
    }

    private static string FormatStatements(BlockSyntax body, string text, string newline)
    {
        var lines = body.SyntaxTree.GetText().Lines;
        var opening = lines.GetLineFromPosition(body.OpenBraceToken.SpanStart);
        if (body.CloseBraceToken.SpanStart < opening.End && !text.Contains(newline))
        {
            return $" {text} ";
        }

        var indent = SourceIndentation.Leading(opening);
        var statementIndent = indent + SourceIndentation.Unit(indent);
        if (body.Statements.Count > 0 && body.Statements[0].SpanStart > opening.End)
        {
            var firstStatement = lines.GetLineFromPosition(body.Statements[0].SpanStart);
            statementIndent = SourceIndentation.Leading(firstStatement);
        }

        return newline + SourceIndentation.Apply(text, statementIndent, newline) + newline + indent;
    }

    public static bool IsImplicitName(string name)
    {
        return name is "Main" or "Equals" or "ReferenceEquals" or "ToString" or "GetHashCode" or "GetType"
            or "Finalize" or "MemberwiseClone" or "GetEnumerator" or "GetAsyncEnumerator" or "MoveNext" or "MoveNextAsync"
            or "Dispose" or "DisposeAsync" or "GetAwaiter" or "GetResult" or "Add" or "Deconstruct" or "GetPinnableReference"
            or "Select" or "SelectMany" or "Where" or "GroupBy" or "Join" or "GroupJoin" or "OrderBy" or "OrderByDescending"
            or "ThenBy" or "ThenByDescending" or "Cast" or "AppendLiteral" or "AppendFormatted"
            || name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal)
            || name.StartsWith("add_", StringComparison.Ordinal) || name.StartsWith("remove_", StringComparison.Ordinal);
    }
}
