using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using VisualBasic = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery;

public class FindFocusCandidatesUseCase(SourceDecoder decoder)
    : IUseCase<FindFocusCandidatesRequest, FindFocusCandidatesResult>
{
    private const int TaskExcerptsPerFile = 12;
    private const int LiteralExcerptsPerFile = 4;
    private const int RetainedExcerpts = 256;
    private const int RankingBatchSize = 64;
    private const int TrimThreshold = RetainedExcerpts * 2;
    private const int MinimumHints = 2;
    private const int MaximumImports = 8;
    private const int LeadLines = 5;
    private const int FollowingLines = 17;
    private const int MaximumTestCharacters = 1100;
    private const int MaximumSourceCharacters = 1950;
    private const int TypeScore = 7;
    private const int DeclarationScore = 11;
    private const int ExactFileScore = 5;
    private const int MaximumHints = 4;
    private const int MentionScore = 2;
    private const int MemberScore = 1;
    private const int NonMemberScore = -3;

    public Result<FindFocusCandidatesResult> Execute(FindFocusCandidatesRequest request)
    {
        try
        {
            // Limit each batch to one source file per available worker
            var batches = request.Files.Chunk(Environment.ProcessorCount);

            // Keep the strongest implementation and test candidates independently
            return FindCandidates(request.Query, batches);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new Result<FindFocusCandidatesResult>.Failure($"Could not read source. {exception.Message}");
        }
    }

    private Result<FindFocusCandidatesResult> FindCandidates(
        ParseFocusQueryResult query,
        IEnumerable<FocusFile[]> batches)
    {
        var candidates = new FindFocusCandidatesResult { FromDescription = query.FromDescription };

        foreach (var batch in batches)
        {
            var analysis = AnalyzeBatch(batch, query);

            if (analysis is not Result<IEnumerable<FocusCandidate>?[]>.Success { Value: var matches })
                return analysis.PropagateFailure<FindFocusCandidatesResult>();

            // A null entry marks unsupported encoding. An empty sequence means the file had no matches
            for (var index = 0; index < batch.Length; index++)
            {
                if (matches[index] != null)
                    continue;

                candidates.FirstSkippedFile ??= Path.GetRelativePath(Environment.CurrentDirectory, batch[index].Path);
                candidates.SkippedCount++;
            }

            var excerpts = matches
                .OfType<IEnumerable<FocusCandidate>>()
                .SelectMany(items => items);

            foreach (var excerpt in excerpts)
            {
                var category = excerpt.IsTest ? candidates.Tests : candidates.Implementation;
                category.Add(excerpt);

                // Bound retained snippets during a checkout-wide search for a common name
                if (category.Count < TrimThreshold)
                    continue;

                var best = TopCandidates(category, RetainedExcerpts);
                category.Clear();
                category.AddRange(best);
            }
        }

        return new Result<FindFocusCandidatesResult>.Success(candidates);
    }

    private Result<IEnumerable<FocusCandidate>?[]> AnalyzeBatch(FocusFile[] batch, ParseFocusQueryResult query)
    {
        var matches = new IEnumerable<FocusCandidate>?[batch.Length];

        if (batch.Length == 1)
        {
            matches[0] = AnalyzeFile(batch[0], query);

            return new Result<IEnumerable<FocusCandidate>?[]>.Success(matches);
        }

        // Report failures in file order, even when later files finish first
        var failures = new string?[batch.Length];
        Parallel.For(0, batch.Length, (index, loop) =>
        {
            try
            {
                matches[index] = AnalyzeFile(batch[index], query);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                failures[index] = $"Could not read source. {error.Message}";
                loop.Break();
            }
        });

        var failure = failures.FirstOrDefault(error => error != null);

        return Result<IEnumerable<FocusCandidate>?[]>.FromValidation(matches, failure);
    }

    private IEnumerable<FocusCandidate>? AnalyzeFile(FocusFile file, ParseFocusQueryResult query)
    {
        var bytes = File.ReadAllBytes(file.Path);
        var source = decoder.DecodeIfSupported(bytes);

        if (source == null)
            return null;

        var found = MatchingTerms(query.Names, source);
        var hints = MatchingTerms(query.Hints, source);

        if (found.Count == 0 && hints.Count < MinimumHints)
            return Enumerable.Empty<FocusCandidate>();

        var limit = query.FromDescription ? TaskExcerptsPerFile : LiteralExcerptsPerFile;
        var excerpts = FindExcerpts(file, source, query, found, hints);
        var best = Enumerable.Empty<FocusCandidate>();

        foreach (var batch in excerpts.Chunk(RankingBatchSize))
        {
            var candidates = best.Concat(batch);
            best = TopCandidates(candidates, limit);
        }

        return best;
    }

    private List<FocusCandidate> TopCandidates(IEnumerable<FocusCandidate> candidates, int limit)
    {
        return candidates
            .OrderByDescending(item => item.Relevance)
            .ThenByDescending(item => item.Declaration)
            .ThenByDescending(item => item.FileMatches.Count)
            .Take(limit)
            .ToList();
    }

    private IEnumerable<FocusCandidate> FindExcerpts(
        FocusFile file,
        string source,
        ParseFocusQueryResult terms,
        IReadOnlyList<string> found,
        IReadOnlyList<string> hints)
    {
        var fileName = Path.GetFileNameWithoutExtension(file.Path);
        var fileMatches = hints.Count == 0 ? found : [.. found, .. hints];
        var nameMatches = MatchingTerms(fileMatches, fileName);
        var exactFile = found.Contains(fileName, StringComparer.OrdinalIgnoreCase);
        var path = Path.GetRelativePath(Environment.CurrentDirectory, file.Path);
        var tree = ParseSource(file.Path, source);
        var root = tree.GetRoot();
        var content = tree.GetText();
        var covered = 0;

        foreach (var line in content.Lines)
        {
            if (line.LineNumber < covered)
                continue;

            var position = MatchPosition(line, fileMatches);

            if (position == null)
                continue;

            var node = root.FindToken(position.Value).Parent;

            if (node == null || IsImport(node))
                continue;

            var member = EnclosingMember(node, position.Value);
            var excerpt = Excerpt(content, position.Value, member, file.IsTest);

            if (member != null)
                covered = excerpt.LastLine;

            var matches = MatchingTerms(found, excerpt.Text);
            var localHints = MatchingTerms(hints, excerpt.Text);

            if (matches.Count == 0 && localHints.Count < MinimumHints)
                continue;

            var identifier = DeclarationName(member ?? node);
            var isMember = member != null && member is not ConstructorDeclarationSyntax;
            var namedType = terms.FromDescription && exactFile && identifier.Equals(fileName, StringComparison.OrdinalIgnoreCase);
            var namedMember = isMember && found.Contains(identifier, StringComparer.OrdinalIgnoreCase);
            var declaration = namedType || namedMember;
            var typeMatches = CountTypeMatches(terms.TypeNames, excerpt.Text);
            var mentions = nameMatches.Count + matches.Count;
            var relevance = Relevance(typeMatches, declaration, exactFile, isMember, mentions, localHints.Count);
            excerpt.Path = path;

            yield return new FocusCandidate
            {
                Excerpt = excerpt,
                IsTest = file.IsTest,
                Declaration = declaration,
                Relevance = relevance,
                Matches = matches,
                Hints = localHints,
                NameMatches = nameMatches,
                FileMatches = fileMatches
            };
        }
    }

    private IReadOnlyList<string> MatchingTerms(IReadOnlyList<string> terms, string text)
    {
        List<string>? matches = null;

        for (var index = 0; index < terms.Count; index++)
        {
            var term = terms[index];

            if (!text.Contains(term, StringComparison.OrdinalIgnoreCase))
                continue;

            matches ??= [];
            matches.Add(term);
        }

        return matches == null ? Array.Empty<string>() : matches;
    }

    private SyntaxTree ParseSource(string path, string source)
    {
        var visualBasic = path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);

        return visualBasic ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
    }

    private int? MatchPosition(TextLine line, IReadOnlyList<string> candidates)
    {
        var text = line.ToString();
        var code = text.TrimStart();

        if (code.StartsWith("//", StringComparison.Ordinal) || code.StartsWith('\''))
            return null;

        for (var index = 0; index < candidates.Count; index++)
        {
            var offset = text.IndexOf(candidates[index], StringComparison.OrdinalIgnoreCase);

            if (offset >= 0)
                return line.Start + offset;
        }

        return null;
    }

    private bool IsImport(SyntaxNode node)
    {
        return node
            .AncestorsAndSelf()
            .Any(item => item is UsingDirectiveSyntax or VisualBasic.ImportsStatementSyntax);
    }

    private SyntaxNode? EnclosingMember(SyntaxNode node, int position)
    {
        return node
            .AncestorsAndSelf()
            .FirstOrDefault(item => IsMember(item) && item.Span.Contains(position));
    }

    private bool IsMember(SyntaxNode node)
    {
        return node is BaseMethodDeclarationSyntax or PropertyDeclarationSyntax or FieldDeclarationSyntax
            or VisualBasic.MethodBlockBaseSyntax or VisualBasic.PropertyBlockSyntax or VisualBasic.FieldDeclarationSyntax;
    }

    private FocusExcerpt Excerpt(SourceText source, int position, SyntaxNode? member, bool isTest)
    {
        var limit = isTest ? MaximumTestCharacters : MaximumSourceCharacters;
        var lines = source.Lines;
        var span = ExcerptSpan(lines, position, member, limit);
        var excerpt = new FocusExcerpt
        {
            FirstLine = lines.IndexOf(span.Start) + 1,
            LastLine = lines.IndexOf(span.End - 1) + 1,
            Text = source.ToString(span)
        };

        if (!isTest || member == null)
            return excerpt;

        var type = TestType(member);

        if (type == null)
            return excerpt;

        excerpt.TestType = type;
        excerpt.Imports = TestImports(member);

        return excerpt;
    }

    private TextSpan ExcerptSpan(TextLineCollection lines, int position, SyntaxNode? member, int limit)
    {
        var hit = lines.IndexOf(position);
        var first = member == null ? hit : lines.IndexOf(member.SpanStart);
        var last = member == null ? Math.Min(first + LeadLines, lines.Count - 1) : lines.IndexOf(member.Span.End - 1);

        if (lines[last].End - lines[first].Start > limit)
        {
            first = Math.Max(first, hit - LeadLines);
            last = Math.Min(last, hit + FollowingLines);
        }

        // A single line may exceed the budget. Keep the matching literal in the clipped text
        var start = lines[first].Start;
        var end = lines[last].End;

        if (end - start > limit)
        {
            start = Math.Clamp(position - limit / 2, start, end - limit);
            end = start + limit;
        }

        return TextSpan.FromBounds(start, end);
    }

    private string? TestType(SyntaxNode member)
    {
        var ancestors = member.Ancestors();
        var type = ancestors
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault();

        if (type != null)
            return type.Identifier.ValueText;

        var block = ancestors
            .OfType<VisualBasic.TypeBlockSyntax>()
            .FirstOrDefault();

        return block?.BlockStatement.Identifier.ValueText;
    }

    private IReadOnlyList<string> TestImports(SyntaxNode member)
    {
        var root = member.SyntaxTree.GetRoot();
        var imports = root switch
        {
            CompilationUnitSyntax unit => member
                .Ancestors()
                .OfType<BaseNamespaceDeclarationSyntax>()
                .SelectMany(scope => scope.Usings)
                .Concat(unit.Usings)
                .Select(item => item.Name?.ToString() ?? string.Empty),
            VisualBasic.CompilationUnitSyntax unit => unit.Imports
                .SelectMany(item => item.ImportsClauses)
                .Select(item => item.ToString()),
            _ => []
        };

        return imports
            .Take(MaximumImports)
            .ToArray();
    }

    private string DeclarationName(SyntaxNode member)
    {
        return member switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
            VisualBasic.TypeStatementSyntax type => type.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            VisualBasic.MethodBlockSyntax method => method.SubOrFunctionStatement.Identifier.ValueText,
            VisualBasic.PropertyBlockSyntax property => property.PropertyStatement.Identifier.ValueText,
            _ => string.Empty,
        };
    }

    private int CountTypeMatches(IReadOnlyList<string> typeNames, string fragment)
    {
        if (typeNames.Count == 0)
            return 0;

        var compact = Regex.Replace(fragment, @"\s+", string.Empty);

        return typeNames.Count(name => compact.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private int Relevance(
        int typeMatches,
        bool declaration,
        bool exactFile,
        bool member,
        int mentions,
        int hints)
    {
        // Favor declarations and exact signatures before counting less specific hints
        var specificity = typeMatches * TypeScore
            + (declaration ? DeclarationScore : 0)
            + (exactFile ? ExactFileScore : 0);
        var evidence = MentionScore * mentions + Math.Min(hints, MaximumHints);

        return specificity + evidence + (member ? MemberScore : NonMemberScore);
    }
}
