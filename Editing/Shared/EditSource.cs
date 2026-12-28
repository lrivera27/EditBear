using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using V = Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public abstract class EditSource
{
    private const string SourceLineBreaks = "\r\n\u0085\u2028\u2029";
    private ILookup<string, MethodTarget>? methodsByName;
    private bool searchedByName;
    private bool? conditional;

    public string Text { get; }
    public string Path { get; }
    public abstract bool Basic { get; }
    public abstract string DocumentationMarker { get; }
    public string Newline { get => field ??= FirstLineEnding(); }
    public SourceText Source { get; }
    public SyntaxNode Root { get => field ??= ParseRoot(); }
    public bool Conditional => conditional ??= !Basic && Root.ContainsDirectives && Root
        .DescendantTrivia()
        .Any(t => t.IsKind(SyntaxKind.IfDirectiveTrivia));
    public IReadOnlyList<SyntaxTrivia> Comments
    {
        get => field ??= Root
            .DescendantTrivia()
            .Where(IsComment)
            .ToArray();
    }

    public IReadOnlyList<string> Directives
    {
        get => field ??= Root.ContainsDirectives
            ? Root
                .DescendantTrivia()
                .Where(t => t.IsDirective)
                .Select(t => t.ToFullString())
                .ToArray()
            : Array.Empty<string>();
    }

    public List<MethodTarget> Methods { get => field ??= ReadMethods(); }
    public string? SyntaxError => Root.ContainsDiagnostics
        ? Root
            .GetDiagnostics()
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)
            ?.ToString()
        : null;

    protected EditSource(string path, string text)
    {
        Text = text;
        Path = path;
        Source = SourceText.From(text);
    }

    private string FirstLineEnding()
    {
        // Match Roslyn's first line without building a line index for every intermediate source
        var text = Text.AsSpan();
        var start = text.IndexOfAny(SourceLineBreaks);

        if (start < 0)
            return "\n";

        var ending = text[start..];

        return ending.StartsWith("\r\n") ? "\r\n" : Text[start].ToString();
    }

    public static EditSource Parse(string path, string text)
    {
        if (path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase))
            return new VisualBasicEditSource(path, text);

        return new CSharpEditSource(path, text);
    }

    protected abstract SyntaxNode ParseRoot();
    protected abstract SyntaxToken ParseToken(string text);
    protected abstract List<MethodTarget> ReadMethods();
    public abstract bool IsComment(SyntaxTrivia trivia);
    public abstract SyntaxNode? SingleClass();
    public abstract Result<MemberDeclaration> ParseMethod(string value);
    public abstract Result<MemberDeclaration> ParseProperty(string value);
    public abstract Result<List<TextChange>> InsertDependency(string dependency, string? position);

    public EditSource WithChanges(List<TextChange> changes)
    {
        var single = changes.Count == 1;
        var fitsSource = single && changes[0].Span.End <= Text.Length;

        if (fitsSource)
            return WithSingleChange(changes[0]);

        var updated = Source
            .WithChanges(changes)
            .ToString();

        return Parse(Path, updated);
    }

    private EditSource WithSingleChange(TextChange change)
    {
        var before = Text.AsSpan(0, change.Span.Start);
        var after = Text.AsSpan(change.Span.End);
        var updated = string.Concat(before, change.NewText, after);

        return Parse(Path, updated);
    }

    public Result<MethodTarget[]> FindMethods(string selector, bool pattern)
    {
        var comparison = Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var parts = selector.Split('(', 2);
        var name = parts[0]
            .Trim()
            .Split('.');
        var methods = Candidates(name[^1], pattern);
        var candidates = methods
            .Where(method =>
            {
                var owner = name.Length == 1 || name.Length == 2 && method.Owner.Equals(name[0], comparison);

                return owner && FileSystemName.MatchesSimpleExpression(name[^1], method.Name, Basic);
            })
            .ToArray();
        var targets = candidates;

        if (parts.Length > 1)
        {
            var parameters = parts[1].Replace(" ", "");
            targets = candidates
                .Where(method => (method.Parameters + ")")
                    .Replace(" ", "")
                    .Equals(parameters, comparison))
                .ToArray();
        }

        if (Basic && name.Length == 1 && targets.Any(target => target.Body != null))
        {
            targets = targets
                .Where(target => target.Body != null)
                .ToArray();
        }

        var ambiguous = !pattern && targets.Length > 1;

        if (targets.Length == 0 || ambiguous)
        {
            var reason = ambiguous ? "Method selector is ambiguous" : pattern ? "No methods matched" : "Could not find method";
            var choices = candidates
                .Select(method => $"'{method.Signature}'")
                .Distinct()
                .Take(2);
            var suggestion = candidates.Length == 0 ? "inspect with just the file path" : string.Join(" or ", choices);

            return new Result<MethodTarget[]>.Failure($"{reason} '{selector}'. Try {suggestion}.");
        }

        return new Result<MethodTarget[]>.Success(targets);
    }

    private IEnumerable<MethodTarget> Candidates(string name, bool pattern)
    {
        // Escapes are interpreted by MatchesSimpleExpression, not by the name index
        if (pattern || name.Contains('\\'))
            return Methods;

        // Only repeated exact lookups on one snapshot need an index
        if (!searchedByName)
        {
            searchedByName = true;

            return Methods;
        }

        var comparer = Basic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        methodsByName ??= Methods.ToLookup(method => method.Name, comparer);

        return methodsByName[name];
    }

    public IEnumerable<TextSpan> Occurrences(string literal, TextSpan range)
    {
        var position = range.Start;

        while (position < range.End)
        {
            var start = Text.IndexOf(literal, position, range.End - position, StringComparison.Ordinal);

            if (start < 0)
                yield break;

            yield return new TextSpan(start, literal.Length);

            position = start + 1;
        }
    }

    public string Position(int offset)
    {
        var line = Line(offset);

        return $"{line.LineNumber + 1}:{offset - line.Start + 1}";
    }

    public bool IsCode(SyntaxNode scope, TextSpan span, bool allowCommentAnchor, bool keepComment)
    {
        // Query only the enclosing method and the exact candidate span
        foreach (var trivia in scope.DescendantTrivia(span))
        {
            if (!trivia.FullSpan.OverlapsWith(span))
                continue;

            if (trivia.IsDirective)
                return false;

            if (IsComment(trivia) && !KeepsComment(span, trivia.FullSpan, allowCommentAnchor, keepComment))
                return false;
        }

        foreach (var token in scope.DescendantTokens(span))
        {
            if (!token.Span.OverlapsWith(span))
                continue;

            var interpolationText = token.Parent is CS.InterpolatedStringTextSyntax or VB.InterpolatedStringTextSyntax;
            var format = token.Parent is CS.InterpolationFormatClauseSyntax or VB.InterpolationFormatClauseSyntax;

            if (interpolationText || format || token.Parent is VB.XmlNodeSyntax)
                return false;

            if (!span.Contains(token.Span) && (token.Parent is CS.LiteralExpressionSyntax or VB.LiteralExpressionSyntax
                || char.IsDigit(Text[span.Start])))
                return false;
        }

        return true;
    }

    private bool KeepsComment(TextSpan match, TextSpan comment, bool allowCommentAnchor, bool keepComment)
    {
        if (allowCommentAnchor && comment == match)
            return true;

        if (!keepComment || !match.Contains(comment))
            return false;

        var prefix = Text[match.Start..comment.Start];

        return !string.IsNullOrWhiteSpace(prefix);
    }

    public int? TokenKind(string text)
    {
        var token = ParseToken(text);

        if (token.ContainsDiagnostics || token.Span.Length != text.Length)
            return null;

        return token.RawKind;
    }

    public bool PreservesTokens(SyntaxNode updated, List<TextChange> changes)
    {
        var shift = 0;

        foreach (var change in changes)
        {
            if (string.IsNullOrEmpty(change.NewText))
                return false;

            var before = Root.FindToken(change.Span.Start);

            if (before.Span != change.Span || !IsSimpleExpression(before))
                return false;

            var expected = new TextSpan(change.Span.Start + shift, change.NewText.Length);
            var after = updated.FindToken(expected.Start);

            var sameToken = after.Span == expected && before.RawKind == after.RawKind;
            var sameRole = before.Parent?.RawKind == after.Parent?.RawKind;

            if (!sameToken || !sameRole)
                return false;

            shift += expected.Length - change.Span.Length;
        }

        return true;
    }

    private bool IsSimpleExpression(SyntaxToken token) =>
        token.Parent is CS.LiteralExpressionSyntax or VB.LiteralExpressionSyntax or CS.IdentifierNameSyntax or VB.IdentifierNameSyntax;

    public string? ValidateComments(EditSource after)
    {
        if (after.SyntaxError?.Contains("CS1035") == true)
            return after.SyntaxError;

        var originalCode = WithoutComments();
        var updatedCode = after.WithoutComments();

        if (Comments.Count != after.Comments.Count || !originalCode.SequenceEqual(updatedCode))
            return "changes text outside comments.";

        for (var i = 0; i < Comments.Count; i++)
        {
            var left = Comments[i];
            var right = after.Comments[i];

            if (left.RawKind != right.RawKind)
                return "changes comment delimiters.";

            if (right.ContainsDiagnostics && !left.ContainsDiagnostics)
                return "Invalid XML documentation.";
        }

        return null;
    }

    private IEnumerable<string> WithoutComments()
    {
        var start = 0;

        for (var index = 0; index < Comments.Count; index++)
        {
            var comment = Comments[index];

            yield return Text[start..comment.FullSpan.Start];

            start = comment.FullSpan.End;
        }

        yield return Text[start..];
    }

    public bool PreservesMethods(EditSource updated, List<TextChange> ordered)
    {
        var before = Methods;
        var after = updated.Methods;

        if (before.Count != after.Count)
            return false;

        // Methods are in source order, so earlier edits never need another scan
        var first = 0;

        for (var index = 0; index < before.Count; index++)
        {
            var prior = before[index];
            var current = after[index];

            if (prior.Signature != current.Signature)
                return false;

            var span = prior.Node.Span;
            first = FirstChange(span, ordered, first);
            var expected = UpdatedLength(span, ordered, first);

            if (current.Node.Span.Length != expected)
                return false;
        }

        return true;
    }

    private int FirstChange(TextSpan method, List<TextChange> changes, int first)
    {
        while (first < changes.Count && changes[first].Span.Start < method.Start)
        {
            first++;
        }

        return first;
    }

    private int UpdatedLength(TextSpan method, List<TextChange> changes, int first)
    {
        var length = method.Length;

        for (var index = first; index < changes.Count; index++)
        {
            var change = changes[index];

            if (change.Span.Start > method.End)
                break;

            if (method.Contains(change.Span))
                length += (change.NewText?.Length ?? 0) - change.Span.Length;
        }

        return length;
    }

    protected Result<MemberDeclaration> Declaration(string name, string declaration)
    {
        var member = new MemberDeclaration { Name = name, Text = declaration };

        return new Result<MemberDeclaration>.Success(member);
    }

    protected Result<string> DependencyName(SyntaxNode type, string dependency)
    {
        if (!Regex.IsMatch(dependency, @"^[A-Za-z_]\w*$"))
            return new Result<string>.Failure("Choose a simple dependency type.");

        var stem = dependency.Length > 1 && dependency[0] == 'I' && char.IsUpper(dependency[1]) ? dependency[1..] : dependency;
        var name = char.ToLowerInvariant(stem[0]) + stem[1..];
        var comparison = Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var conflict = type
            .DescendantTokens()
            .Any(t => t.ValueText.Equals(name, comparison) || t.ValueText.Equals("_" + name, comparison)
            || t.ValueText.Equals(dependency, comparison));

        var keyword = Basic
            ? V.SyntaxFacts.GetKeywordKind(name) != V.SyntaxKind.None
            : SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None;

        if (conflict || keyword)
            return new Result<string>.Failure("Choose an unused dependency type and name.");

        return new Result<string>.Success(name);
    }

    protected string MemberIndent(int closing, IEnumerable<SyntaxNode> members)
    {
        var outer = Indent(closing);

        return members
            .Select(member => Indent(member.SpanStart))
            .FirstOrDefault(indent => indent.Length > outer.Length)
            ?? outer + (outer.Contains('\t') ? "\t" : "    ");
    }

    public Result<List<TextChange>> AppendMembers(SyntaxNode type, List<string> declarations, bool method)
    {
        if (type is CS.ClassDeclarationSyntax cs)
            return AppendMembers(cs.SpanStart, cs.CloseBraceToken.SpanStart, [.. cs.Members], declarations, method);

        if (type is VB.ClassBlockSyntax vb)
            return AppendMembers(vb.SpanStart, vb.EndClassStatement.SpanStart, [.. vb.Members], declarations, method);

        return new Result<List<TextChange>>.Failure("Expected one nonpartial class.");
    }

    private Result<List<TextChange>> AppendMembers(
        int start,
        int closing,
        List<SyntaxNode> members,
        List<string> declarations,
        bool method)
    {
        var indent = MemberIndent(closing, members);
        var blocks = declarations.Select(d => Block(d, indent));
        var added = string.Join(Newline, blocks);
        var line = Line(closing);
        var inline = !string.IsNullOrWhiteSpace(Text[line.Start..closing]);
        var position = inline ? closing : line.Start;
        var point = SkipBlanks(position);
        var gap = inline || method && (point != position || HasGap(members));
        var prefix = gap ? Newline : "";
        var suffix = inline ? Indent(start) : "";
        var span = TextSpan.FromBounds(point, position);
        var change = new TextChange(span, prefix + added + Newline + suffix);

        return new Result<List<TextChange>>.Success([change]);
    }

    public bool InUse(string name)
    {
        var comparison = Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var accessor = Basic && (name.StartsWith("get_", comparison) || name.StartsWith("set_", comparison));

        return Root
            .DescendantTokens()
            .Any(t =>
            {
                if (t.Parent is VB.ModifiedIdentifierSyntax { Parent: VB.ParameterSyntax } or CS.ParameterSyntax)
                    return false;

                return t.ValueText.Equals(name, comparison) || accessor && t.ValueText.Equals(name[4..], comparison);
            });
    }

    private int SkipBlanks(int start)
    {
        var line = Line(start).LineNumber;

        while (line > 0 && string.IsNullOrWhiteSpace(Source.Lines[line - 1].ToString()))
        {
            line--;
            start = Source.Lines[line].Start;
        }

        return start;
    }

    private bool HasGap(List<SyntaxNode> members)
    {
        if (members.Count < 2)
            return false;

        var previous = Line(members[^2].Span.End);
        var end = Line(members[^1].SpanStart);

        return previous.LineNumber + 1 < end.LineNumber
            && string.IsNullOrWhiteSpace(Source.Lines[previous.LineNumber + 1].ToString());
    }

    public TextLine Line(int position) => Source.Lines.GetLineFromPosition(position);

    public string Indent(int position)
    {
        var line = Line(position).ToString();

        return line[..(line.Length - line.TrimStart().Length)];
    }

    public string BodyIndent(TextSpan span, string old, string indent)
    {
        var first = span.End - old.TrimStart().Length;

        if (first < span.End && Line(first).LineNumber > Line(span.Start).LineNumber)
            return Indent(first);

        return indent + (indent.Contains('\t') ? "\t" : "    ");
    }

    public string Block(string value, string indent)
    {
        var lines = value
            .ReplaceLineEndings("\n")
            .TrimEnd(' ', '\t')
            .Split('\n')
            .SkipWhile(string.IsNullOrWhiteSpace)
            .ToList();

        if (lines.Count != 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);

        var offset = lines
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Length - l.TrimStart().Length)
            .DefaultIfEmpty()
            .Min();
        var rebased = lines.Select(l => string.IsNullOrWhiteSpace(l) ? "" : indent + l[offset..]);

        return string.Join(Newline, rebased);
    }

    public string Rebase(TextSpan match, string value)
    {
        var indent = Indent(match.Start);

        if (Line(match.Start).Start + indent.Length != match.Start || value.EndsWith(Newline, StringComparison.Ordinal)
            || value.StartsWith(Newline, StringComparison.Ordinal) || MultilineData(value))
            return value;

        var lines = value.Split(Newline);

        if (lines
            .Skip(1)
            .Where(l => l.Length > 0)
            .All(l => l.StartsWith(indent, StringComparison.Ordinal)))
            return value.TrimStart(' ', '\t');

        var block = Block(value, indent);

        return block.TrimStart(' ', '\t');
    }

    public Result<List<TextChange>> InsertAtLine(TextSpan range, TextSpan match, string value, bool before)
    {
        if (string.IsNullOrWhiteSpace(value) || MultilineData(value))
            return new Result<List<TextChange>>.Failure("requires a snippet without multiline literals. Use --replace.");

        var literal = Text[match.Start..match.End];
        var first = match.End - literal.TrimStart().Length;
        var last = match.Start + literal.TrimEnd().Length - 1;
        var line = Line(before ? first : last);
        var point = before ? line.Start : line.End;

        if (point < range.Start || point > range.End)
            return new Result<List<TextChange>>.Failure("crosses a method boundary.");

        var indent = Indent(line.Start);
        var block = Block(value, indent);
        var insertion = before ? block + Newline : Newline + block;
        var span = new TextSpan(point, 0);
        var change = new TextChange(span, insertion);

        return new Result<List<TextChange>>.Success([change]);
    }

    public bool MultilineData(string value)
    {
        if (!value.Contains('\n') && !value.Contains('\r'))
            return false;

        var snippet = Parse(Path, value);
        var tokens = snippet.Root.DescendantTokens(descendIntoTrivia: true);

        return tokens.Any(t => t.Text.IndexOfAny(['\r', '\n']) >= 0 && t.Text.Contains('"'))
            || snippet.Root
                .DescendantNodes()
                .Any(n => n is VB.XmlNodeSyntax or VB.InterpolatedStringExpressionSyntax or CS.InterpolatedStringExpressionSyntax
                && n
                    .ToString()
                    .IndexOfAny(['\r', '\n']) >= 0)
            || value.Contains("@\"") && value.Contains("#if");
    }
}
