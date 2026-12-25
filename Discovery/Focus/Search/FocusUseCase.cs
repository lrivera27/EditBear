namespace EditBear.Discovery;

public class FocusUseCase(SourceDecoder decoder, FocusSource focusSource)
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

    public FocusResult Execute(DirectoryInfo directory, FocusTerms terms, IEnumerable<FileInfo> files)
    {
        try
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return new FocusResult { Error = "Choose a directory without a link." };
            }

            return Search(directory, terms, files);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new FocusResult { Error = $"Could not read source. {exception.Message}" };
        }
    }

    private FocusResult Search(DirectoryInfo directory, FocusTerms terms, IEnumerable<FileInfo> files)
    {
        var result = new FocusResult();
        var implementation = new List<FocusExcerpt>();
        var tests = new List<FocusExcerpt>();
        var sources = files.Where(IsSource);
        foreach (var batch in sources.Chunk(Environment.ProcessorCount))
        {
            var analysis = AnalyzeBatch(batch, directory, terms);
            if (analysis.Error != null)
            {
                return new FocusResult { Error = analysis.Error };
            }

            for (var index = 0; index < batch.Length; index++)
            {
                // An excerpt search can use the other files. Checked edits still require full coverage
                if (analysis.Matches[index] is not { } excerpts)
                {
                    result.FirstSkippedFile ??= Path.GetRelativePath(Environment.CurrentDirectory, batch[index].FullName);
                    result.SkippedCount++;
                    continue;
                }

                foreach (var match in excerpts)
                {
                    var candidates = match.IsTest ? tests : implementation;
                    Keep(candidates, match);
                }
            }
        }

        if (terms.FromDescription)
        {
            WeighTerms(implementation);
            WeighTerms(tests);
        }

        // Keep a test example even when the main project has hundreds of call sites
        result.Matches = Select(implementation, ImplementationCharacters, ImplementationSections);
        var examples = Select(tests, TestCharacters, TestSections);
        result.Matches.AddRange(examples);
        return result;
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

    private void WeighTerms(List<FocusExcerpt> excerpts)
    {
        // Terms repeated in nearly every file give little evidence about which method to show
        var files = excerpts.DistinctBy(item => item.Path).ToList();
        var weights = files.SelectMany(item => item.FileMatches).GroupBy(term => term)
            .ToDictionary(group => group.Key, group =>
            {
                var inverseFrequency = (files.Count + 1.0) / (group.Count() + 1);
                return Math.Log2(inverseFrequency);
            });
        foreach (var item in excerpts)
        {
            var literal = item.Matches.Any(term => term.StartsWith('-'));
            var local = item.Matches.Sum(term => weights[term]);
            var context = item.Hints.Sum(term => weights[term]);
            var file = item.FileMatches.Sum(term => weights[term]);
            var name = item.NameMatches.Sum(term => weights[term]);
            var exactNumber = literal && !item.IsTest ? NegativeNumberScore : 0;
            item.Weight = local + Math.Min(context, MaximumContextScore) + file / 4 + name + exactNumber;
        }
    }

    private void Keep(List<FocusExcerpt> candidates, FocusExcerpt match)
    {
        // Bound retained snippets during a checkout-wide search for a common name
        candidates.Add(match);
        if (candidates.Count >= RetainedExcerpts * 2)
        {
            var best = Rank(candidates).Take(RetainedExcerpts).ToList();
            candidates.Clear();
            candidates.AddRange(best);
        }
    }

    private List<FocusExcerpt> Best(IEnumerable<FocusExcerpt> excerpts, int limit)
    {
        var best = new List<FocusExcerpt>();
        foreach (var batch in excerpts.Chunk(RankingBatchSize))
        {
            var candidates = best.Concat(batch);
            best = Rank(candidates).Take(limit).ToList();
        }

        return best;
    }

    // Favor declarations and exact signatures before counting less specific hints
    private double Relevance(FocusExcerpt match)
    {
        var specificity = match.TypeMatches * TypeScore
            + (match.Declaration ? DeclarationScore : 0)
            + (match.ExactFile ? ExactFileScore : 0);
        var mentions = 2 * (match.NameMatches.Count + match.Matches.Count)
            + Math.Min(match.Hints.Count, MaximumHints);
        return specificity + mentions + (match.Member ? 1 : -3) + match.Weight;
    }

    private IOrderedEnumerable<FocusExcerpt> Rank(IEnumerable<FocusExcerpt> matches)
    {
        return matches.OrderByDescending(Relevance)
            .ThenByDescending(match => match.Declaration)
            .ThenByDescending(match => match.FileMatches.Count);
    }

    private List<FocusExcerpt> Select(List<FocusExcerpt> matches, int maximumCharacters, int maximumSections)
    {
        var selected = new List<FocusExcerpt>();
        var remaining = maximumCharacters;
        var seen = new HashSet<string>();
        var ranked = Rank(matches).ToList();
        while (selected.Count < maximumSections)
        {
            var fitting = ranked.Where(item => item.Path.Length + item.Text.Length + item.Context.Length <= remaining);
            var next = fitting.OrderByDescending(item => Relevance(item) + NewTermScore * item.Matches.Count(term => !seen.Contains(term)))
                .FirstOrDefault();
            if (next == null)
            {
                break;
            }

            selected.Add(next);
            remaining -= next.Path.Length + next.Text.Length + next.Context.Length;
            seen.UnionWith(next.Matches);
            ranked.RemoveAll(item => item.Path == next.Path && item.FirstLine <= next.LastLine && item.LastLine >= next.FirstLine);
        }

        return selected;
    }
}
