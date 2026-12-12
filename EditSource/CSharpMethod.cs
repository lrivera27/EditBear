using System.Diagnostics.CodeAnalysis;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class CSharpMethod
{
    internal static bool TryParse(string source, out CompilationUnitSyntax root, out string error)
    {
        root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var syntaxError = root.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (syntaxError is not null)
        {
            error = $"Fix the C# syntax error first. {syntaxError}";
            return false;
        }

        if (root.ContainsDirectives)
        {
            error = "Choose a C# file without preprocessor directives.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    internal static bool TryFind(
        string source,
        string name,
        [NotNullWhen(true)] out MethodDeclarationSyntax? method,
        out string error)
    {
        method = null;
        if (string.IsNullOrWhiteSpace(name))
        {
            error = "Choose a nonblank method name.";
            return false;
        }

        if (!TryParse(source, out var root, out error))
        {
            return false;
        }

        var matches = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(candidate => candidate.Identifier.ValueText == name)
            .Take(2)
            .ToList();
        if (matches.Count == 0)
        {
            error = $"Could not find a method named '{name}'.";
            return false;
        }

        if (matches.Count > 1)
        {
            error = $"'{name}' is ambiguous. More than one method has that name.";
            return false;
        }

        if (matches[0] is { Body: null, ExpressionBody: null })
        {
            error = $"Method '{name}' has no body.";
            return false;
        }

        method = matches[0];
        error = string.Empty;
        return true;
    }

    internal static SourceEditContent Scope(string source, string name, Func<string, SourceEditContent> edit)
    {
        if (!TryFind(source, name, out var method, out var error))
        {
            return new SourceEditContent { Error = error };
        }

        var start = method.Body?.OpenBraceToken.Span.End ?? method.ExpressionBody!.Expression.SpanStart;
        var end = method.Body?.CloseBraceToken.SpanStart ?? method.ExpressionBody!.Expression.Span.End;
        var result = edit(source[start..end]);
        if (result.Error.Length > 0)
        {
            return result;
        }

        // Keep the original closing brace or semicolon at the end of the same declaration
        var edited = string.Concat(source.AsSpan(0, start), result.RemainingSource, source.AsSpan(end));
        if (!TryFind(edited, name, out var updated, out error))
        {
            return new SourceEditContent { Error = error };
        }

        if (updated.Span.End != method.Span.End + edited.Length - source.Length)
        {
            return new SourceEditContent { Error = "The change would cross the method boundary." };
        }

        return new SourceEditContent { RemainingSource = edited };
    }

    internal static SourceEditContent ReplaceBody(string source, string name, string text, string newline)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SourceEditContent { Error = "Supply a nonblank method body." };
        }

        if (!TryFind(source, name, out var method, out var error))
        {
            return new SourceEditContent { Error = error };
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

        return new SourceEditContent { RemainingSource = string.Concat(source.AsSpan(0, start), replacement, source.AsSpan(end)) };
    }

    private static string FormatStatements(BlockSyntax body, string text, string newline)
    {
        var lines = body.SyntaxTree.GetText().Lines;
        var opening = lines.GetLineFromPosition(body.OpenBraceToken.SpanStart);
        if (body.CloseBraceToken.SpanStart < opening.End && !text.Contains(newline))
        {
            return $" {text} ";
        }

        var indent = Indentation(opening);
        var statementIndent = indent + (indent.Contains('\t') ? "\t" : "    ");
        if (body.Statements.Count > 0 && body.Statements[0].SpanStart > opening.End)
        {
            statementIndent = Indentation(lines.GetLineFromPosition(body.Statements[0].SpanStart));
        }

        return newline + SourceIndentation.Apply(text, statementIndent, newline) + newline + indent;
    }

    private static string Indentation(TextLine line)
    {
        var text = line.ToString();
        return text[..(text.Length - text.TrimStart().Length)];
    }
}
