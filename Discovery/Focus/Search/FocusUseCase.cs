namespace EditBear.Discovery;

public class FocusUseCase(SourceDecoder decoder, FocusSource focusSource)
    : IUseCase<DiscoverFilesResult<ParseFocusQueryResult>, FocusResult>
{
    private const int TaskExcerptsPerFile = 12;
    private const int LiteralExcerptsPerFile = 4;
    private const int ImplementationCharacters = 4200;
    private const int ImplementationSections = 5;
    private const int TestCharacters = 2200;
    private const int TestSections = 3;
    private const int TypeScore = 7;
    private const int DeclarationScore = 11;
    private const int ExactFileScore = 5;
    private const int MaximumHints = 4;
    private const int NewTermScore = 3;
    private const int NegativeNumberScore = 11;
    private const int MaximumContextScore = 10;
    private const int RetainedExcerpts = 256;
    private const int RankingBatchSize = 64;
    private const int MentionScore = 2;
    private const int MemberScore = 1;
    private const int NonMemberScore = -3;
    private const int FileWeightDivisor = 4;
    private const int TrimThreshold = RetainedExcerpts * 2;

    public Result<FocusResult> Execute(DiscoverFilesResult<ParseFocusQueryResult> files)
    {
        var query = files.Request;

        try
        {
            // Reject linked directories before enumerating source files
            if (query.Directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return new Result<FocusResult>.Failure("Choose a directory without a link.");
            }

            // Read source files in batches and retain the strongest excerpts
            var candidates = FindCandidates(query.Directory, query.Terms, files.Files);

            if (candidates.Error != null)
            {
                return new Result<FocusResult>.Failure(candidates.Error);
            }

            // Keep a test example even when the main project has hundreds of call sites
            var implementation = Select(candidates.Implementation, ImplementationCharacters, ImplementationSections);
            var tests = Select(candidates.Tests, TestCharacters, TestSections);

            var result = new FocusResult
            {
                Matches = [.. implementation, .. tests],
                FirstSkippedFile = candidates.FirstSkippedFile,
                SkippedCount = candidates.SkippedCount
            };

            return new Result<FocusResult>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new Result<FocusResult>.Failure($"Could not read source. {exception.Message}");
        }
    }

    private FocusCandidates FindCandidates(DirectoryInfo directory, FocusTerms terms, IEnumerable<FileInfo> files)
    {
        var candidates = new FocusCandidates();
        var batches = files
            .Where(IsSource)
            .Chunk(Environment.ProcessorCount);

        foreach (var batch in batches)
        {
            var analysis = AnalyzeBatch(batch, directory, terms);

            if (analysis.Error != null)
            {
                return new FocusCandidates { Error = analysis.Error };
            }

            // Excerpt searches can still use the files that decoded successfully
            for (var index = 0; index < batch.Length; index++)
            {
                if (analysis.Matches[index] != null)
                {
                    continue;
                }

                candidates.FirstSkippedFile ??= Path.GetRelativePath(Environment.CurrentDirectory, batch[index].FullName);
                candidates.SkippedCount++;
            }

            var excerpts = analysis.Matches
                .OfType<List<FocusExcerpt>>()
                .SelectMany(matches => matches);

            foreach (var excerpt in excerpts)
            {
                var category = excerpt.IsTest ? candidates.Tests : candidates.Implementation;
                category.Add(excerpt);

                // Bound retained snippets during a checkout-wide search for a common name
                if (category.Count >= TrimThreshold)
                {
                    var best = TopCandidates(category, RetainedExcerpts);
                    category.Clear();
                    category.AddRange(best);
                }
            }
        }

        if (!terms.FromDescription)
        {
            return candidates;
        }

        // Give rare terms more weight within each category
        foreach (var category in new[] { candidates.Implementation, candidates.Tests })
        {
            var weights = TermWeights(category);

            foreach (var excerpt in category)
            {
                excerpt.Weight = ExcerptWeight(excerpt, weights);
            }
        }

        return candidates;
    }

    private bool IsSource(FileInfo file)
    {
        return file.Extension.ToLowerInvariant() is ".cs" or ".vb";
    }

    private FocusBatchResult AnalyzeBatch(FileInfo[] batch, DirectoryInfo directory, FocusTerms terms)
    {
        var perFile = terms.FromDescription ? TaskExcerptsPerFile : LiteralExcerptsPerFile;
        var matches = new List<FocusExcerpt>?[batch.Length];

        if (batch.Length == 1)
        {
            matches[0] = AnalyzeFile(batch[0], directory, terms, perFile);

            return new FocusBatchResult { Matches = matches };
        }

        // Report failures in file order, even when later files finish first
        var failures = new string?[batch.Length];
        Parallel.For(0, batch.Length, (index, loop) =>
        {
            try
            {
                matches[index] = AnalyzeFile(batch[index], directory, terms, perFile);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                failures[index] = $"Could not read source. {error.Message}";
                loop.Break();
            }
        });

        var failure = failures.FirstOrDefault(error => error != null);

        return new FocusBatchResult { Matches = matches, Error = failure };
    }

    private List<FocusExcerpt>? AnalyzeFile(
        FileInfo file,
        DirectoryInfo directory,
        FocusTerms terms,
        int perFile)
    {
        var bytes = File.ReadAllBytes(file.FullName);
        var source = decoder.DecodeIfSupported(bytes);

        if (source == null)
        {
            return null;
        }

        var excerpts = focusSource.Excerpts(file, source, terms, directory);

        return Best(excerpts, perFile);
    }

    private List<FocusExcerpt> Best(IEnumerable<FocusExcerpt> excerpts, int limit)
    {
        var best = new List<FocusExcerpt>();

        foreach (var batch in excerpts.Chunk(RankingBatchSize))
        {
            var candidates = best.Concat(batch);
            best = TopCandidates(candidates, limit);
        }

        return best;
    }

    private List<FocusExcerpt> TopCandidates(IEnumerable<FocusExcerpt> candidates, int limit)
    {
        return Rank(candidates)
            .Take(limit)
            .ToList();
    }

    private Dictionary<string, double> TermWeights(List<FocusExcerpt> excerpts)
    {
        // Terms repeated in nearly every file give little evidence about which method to show
        var files = excerpts
            .DistinctBy(item => item.Path)
            .ToList();

        return files
            .SelectMany(item => item.FileMatches)
            .GroupBy(term => term)
            .ToDictionary(group => group.Key, group =>
            {
                var inverseFrequency = (files.Count + 1.0) / (group.Count() + 1);

                return Math.Log2(inverseFrequency);
            });
    }

    private double ExcerptWeight(FocusExcerpt item, Dictionary<string, double> weights)
    {
        var literal = item.Matches.Any(term => term.StartsWith('-'));
        var local = item.Matches.Sum(term => weights[term]);
        var context = item.Hints.Sum(term => weights[term]);
        var file = item.FileMatches.Sum(term => weights[term]);
        var name = item.NameMatches.Sum(term => weights[term]);
        var exactNumber = literal && !item.IsTest ? NegativeNumberScore : 0;

        return local + Math.Min(context, MaximumContextScore) + file / FileWeightDivisor + name + exactNumber;
    }

    private IOrderedEnumerable<FocusExcerpt> Rank(IEnumerable<FocusExcerpt> matches)
    {
        return matches
            .OrderByDescending(Relevance)
            .ThenByDescending(match => match.Declaration)
            .ThenByDescending(match => match.FileMatches.Count);
    }

    private double Relevance(FocusExcerpt match)
    {
        // Favor declarations and exact signatures before counting less specific hints
        var specificity = match.TypeMatches * TypeScore
            + (match.Declaration ? DeclarationScore : 0)
            + (match.ExactFile ? ExactFileScore : 0);
        var mentions = MentionScore * (match.NameMatches.Count + match.Matches.Count)
            + Math.Min(match.Hints.Count, MaximumHints);

        return specificity + mentions + (match.Member ? MemberScore : NonMemberScore) + match.Weight;
    }

    private List<FocusExcerpt> Select(List<FocusExcerpt> matches, int maximumCharacters, int maximumSections)
    {
        var selected = new List<FocusExcerpt>();
        var remaining = maximumCharacters;
        var seen = new HashSet<string>();
        var ranked = Rank(matches).ToList();

        while (selected.Count < maximumSections)
        {
            var next = SelectNext(ranked, seen, remaining);

            if (next == null)
            {
                break;
            }

            selected.Add(next);
            remaining -= CharacterCount(next);
            seen.UnionWith(next.Matches);
            ranked.RemoveAll(item => item.Path == next.Path
                && item.FirstLine <= next.LastLine
                && item.LastLine >= next.FirstLine);
        }

        return selected;
    }

    private FocusExcerpt? SelectNext(List<FocusExcerpt> ranked, HashSet<string> seen, int remaining)
    {
        return ranked
            .Where(item => CharacterCount(item) <= remaining)
            .OrderByDescending(item =>
            {
                var relevance = Relevance(item);
                var newTerms = item.Matches.Count(term => !seen.Contains(term));

                return relevance + NewTermScore * newTerms;
            })
            .FirstOrDefault();
    }

    private int CharacterCount(FocusExcerpt excerpt)
    {
        return excerpt.Path.Length + excerpt.Text.Length + excerpt.Context.Length;
    }
}
