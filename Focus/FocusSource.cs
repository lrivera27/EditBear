using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using VisualBasic = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Focus;

internal static class FocusSource
{
    public static IEnumerable<FocusExcerpt> Excerpts(FileInfo file, FocusTerms terms, bool isTest)
    {
        var source = SourceFiles.Read(file.FullName);
        var found = MatchingTerms(terms.Names, source);
        if (found.Count == 0)
        {
            yield break;
        }

        var fileName = Path.GetFileNameWithoutExtension(file.Name);
        var named = MatchingTerms(terms.Names, fileName);
        var candidates = named.Count == 0 ? found : found.Concat(terms.Hints).ToList();
        var path = Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
        var visualBasic = file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
        SyntaxTree tree = visualBasic ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var content = tree.GetText();
        var covered = 0;
        foreach (var line in content.Lines)
        {
            if (line.LineNumber < covered)
            {
                continue;
            }

            var text = line.ToString();
            var term = candidates.FirstOrDefault(value => text.Contains(value, StringComparison.OrdinalIgnoreCase));
            if (term == null)
            {
                continue;
            }

            var code = text.TrimStart();
            if (code.StartsWith("//", StringComparison.Ordinal) || code.StartsWith('\''))
            {
                continue;
            }

            var position = line.Start + text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            var token = root.FindToken(position);
            var nodes = token.Parent?.AncestorsAndSelf();
            if (nodes == null || nodes.Any(node => node is UsingDirectiveSyntax or VisualBasic.ImportsStatementSyntax))
            {
                continue;
            }

            var member = nodes.FirstOrDefault(node => IsMember(node) && node.Span.Contains(position));
            var section = Excerpt(content, position, member, isTest);
            if (member != null)
            {
                covered = section.LastLine;
            }

            var fragment = section.Text;
            section.Path = path;
            section.IsTest = isTest;
            section.Matches = MatchingTerms(found, fragment);
            section.HintMatches = terms.Hints.Count(hint => fragment.Contains(hint, StringComparison.OrdinalIgnoreCase));
            section.Context = isTest ? TestContext(root, member) : string.Empty;
            section.NameMatches = named.Count;
            section.FileMatches = found.Count;
            var identifier = DeclarationName(member);
            section.Member = member != null && (!isTest || member is not ConstructorDeclarationSyntax);
            section.Declaration = found.Contains(identifier, StringComparer.OrdinalIgnoreCase);
            yield return section;
        }
    }

    private static string TestContext(SyntaxNode root, SyntaxNode? member)
    {
        const int maximumCharacters = 240;
        if (member == null)
        {
            return string.Empty;
        }

        var type = member.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText
            ?? member.Ancestors().OfType<VisualBasic.TypeBlockSyntax>().FirstOrDefault()?.BlockStatement.Identifier.ValueText;
        var imports = root switch
        {
            CompilationUnitSyntax unit => member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
                .SelectMany(scope => scope.Usings).Concat(unit.Usings).Select(item => item.Name?.ToString()),
            VisualBasic.CompilationUnitSyntax unit => unit.Imports.SelectMany(item => item.ImportsClauses).Select(item => item.ToString()),
            _ => [],
        };
        const int maximumImports = 8;
        var visible = imports.Take(maximumImports);
        var names = string.Join(", ", visible);
        var context = names.Length > 0 ? $" [{type} | {names}]" : $" [{type}]";
        return type == null || context.Length > maximumCharacters ? string.Empty : context;
    }

    private static List<string> MatchingTerms(List<string> terms, string text)
    {
        return terms.Where(term => text.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static bool IsMember(SyntaxNode node)
    {
        return node is BaseMethodDeclarationSyntax or PropertyDeclarationSyntax or FieldDeclarationSyntax
            or VisualBasic.MethodBlockBaseSyntax or VisualBasic.PropertyBlockSyntax or VisualBasic.FieldDeclarationSyntax;
    }

    private static string DeclarationName(SyntaxNode? member)
    {
        return member switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            VisualBasic.MethodBlockSyntax method => method.SubOrFunctionStatement.Identifier.ValueText,
            VisualBasic.PropertyBlockSyntax property => property.PropertyStatement.Identifier.ValueText,
            _ => string.Empty,
        };
    }

    private static FocusExcerpt Excerpt(SourceText source, int position, SyntaxNode? member, bool isTest)
    {
        const int leadLines = 5;
        const int followingLines = 10;
        const int maximumTestCharacters = 1100;
        const int maximumSourceCharacters = 1950;
        var limit = isTest ? maximumTestCharacters : maximumSourceCharacters;
        var lines = source.Lines;
        var hit = lines.IndexOf(position);
        var first = member == null ? hit : lines.IndexOf(member.SpanStart);
        var last = member == null ? Math.Min(first + followingLines, lines.Count - 1) : lines.IndexOf(member.Span.End - 1);
        if (lines[last].End - lines[first].Start > limit)
        {
            first = Math.Max(first, hit - leadLines);
            last = Math.Min(last, hit + followingLines);
        }

        // A single line may exceed the budget. Keep the matching literal in the clipped text
        var start = lines[first].Start;
        var end = lines[last].End;
        if (end - start > limit)
        {
            start = Math.Clamp(position - limit / 2, start, end - limit);
            end = start + limit;
        }

        var span = TextSpan.FromBounds(start, end);
        var fragment = source.ToString(span);
        return new FocusExcerpt { FirstLine = lines.IndexOf(start) + 1, LastLine = lines.IndexOf(end - 1) + 1, Text = fragment };
    }
}
