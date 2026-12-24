using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class CSharpMethod
{
    internal static bool HasTestAttribute(MethodDeclarationSyntax method)
    {
        var names = method.AttributeLists.SelectMany(list => list.Attributes).Select(AttributeName);
        return names.Any(name => name is "Test" or "TestCase" or "TestCaseSource" or "Theory" or "Fact" or "TestMethod" or "DataTestMethod");
    }

    internal static string AttributeName(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };

        return name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
    }

    internal static SyntaxSelection<CompilationUnitSyntax> Parse(
        string source,
        bool allowDirectives = false,
        EditedTree? file = null)
    {
        var tree = file?.Parse(source) ?? CSharpSyntaxTree.ParseText(source);
        var root = tree.GetCompilationUnitRoot();
        var syntaxError = root.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (syntaxError is not null)
        {
            return new SyntaxSelection<CompilationUnitSyntax> { Error = $"Fix the C# syntax error first. {syntaxError}" };
        }

        // Roslyn only sees active declarations, so edits cannot validate every branch
        if (root.ContainsDirectives && !allowDirectives)
        {
            return new SyntaxSelection<CompilationUnitSyntax> { Error = "Choose a C# file without preprocessor directives." };
        }

        return new SyntaxSelection<CompilationUnitSyntax> { Node = root };
    }

    internal static SyntaxSelection<MethodDeclarationSyntax> Find(
        string source,
        string name,
        EditedTree? file = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new SyntaxSelection<MethodDeclarationSyntax> { Error = MethodSelector.MissingName };
        }

        var parsed = ParseForEdit(source, file);
        if (parsed.Node is not { } root)
        {
            return new SyntaxSelection<MethodDeclarationSyntax> { Error = parsed.Error };
        }

        return Find(root, name);
    }

    internal static SyntaxSelection<CompilationUnitSyntax> ParseForEdit(string source, EditedTree? file)
    {
        var parsed = Parse(source, allowDirectives: true, file);
        if (parsed.Node is not { ContainsDirectives: true } root || !root.DescendantTrivia().Any(UnsupportedDirective))
        {
            return parsed;
        }

        return new SyntaxSelection<CompilationUnitSyntax>
        {
            Error = "Method edits only support #region, #nullable and #pragma warning preprocessor directives.",
        };
    }

    private static bool UnsupportedDirective(SyntaxTrivia trivia)
    {
        return trivia.IsDirective && trivia.Kind() is not (SyntaxKind.RegionDirectiveTrivia or SyntaxKind.EndRegionDirectiveTrivia
            or SyntaxKind.NullableDirectiveTrivia or SyntaxKind.PragmaWarningDirectiveTrivia);
    }

    internal static SyntaxSelection<MethodDeclarationSyntax> Find(
        CompilationUnitSyntax root,
        string name,
        bool requireBody = true)
    {
        var selector = new MethodSelector(name);
        var candidates = Candidates(root, selector);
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

    internal static IEnumerable<MethodDeclarationSyntax> Candidates(CompilationUnitSyntax root, MethodSelector selector)
    {
        return CSharpOutline.Declarations(root).OfType<MethodDeclarationSyntax>()
            .Where(candidate => candidate.Parent is TypeDeclarationSyntax owner
                && selector.MatchesName(owner.Identifier.ValueText, candidate.Identifier.ValueText));
    }

    internal static string QualifiedName(MethodDeclarationSyntax method)
    {
        var owner = method.Ancestors().OfType<TypeDeclarationSyntax>().First();
        var signature = Signature(method);
        return $"{owner.Identifier.ValueText}.{method.Identifier.ValueText}{signature}";
    }

    internal static bool MatchesSignature(MethodSelector selector, BaseMethodDeclarationSyntax method)
    {
        if (!selector.HasSignature)
        {
            return true;
        }

        var signature = Signature(method);
        return selector.MatchesSignature(signature);
    }

    internal static string Signature(BaseMethodDeclarationSyntax method)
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

    internal static SourceEditContent ReplaceBody(
        string source,
        string name,
        string text,
        string newline,
        EditedTree? file = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SourceEditContent { Error = "Supply a nonblank method body." };
        }

        var lookup = Find(source, name, file);
        if (lookup.Node is not { } method)
        {
            return new SourceEditContent { Error = lookup.Error };
        }

        var update = BodyReplacement(source, method, name, text, newline);
        if (update.Error.Length > 0)
        {
            return update;
        }

        var span = MethodBody.GetSpan(method);
        var prefix = source.AsSpan(0, span.Start);
        var suffix = source.AsSpan(span.End);
        return new SourceEditContent { RemainingSource = string.Concat(prefix, update.RemainingSource, suffix) };
    }

    internal static SourceEditContent BodyReplacement(
        string source,
        MethodDeclarationSyntax method,
        string name,
        string text,
        string newline)
    {
        var snippet = SourceIndentation.RelativeSnippet(text, newline);
        var replacement = snippet.Trim();
        var body = method.Body;
        var replaced = MethodBody.GetSpan(method);
        var start = replaced.Start;
        var end = replaced.End;
        if (method.ContainsDirectives && method.DescendantTrivia(replaced).Any(trivia => trivia.IsDirective))
        {
            return new SourceEditContent { Error = "Use --in with --replace to keep directives inside the method body." };
        }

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

        return new SourceEditContent { RemainingSource = replacement };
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
