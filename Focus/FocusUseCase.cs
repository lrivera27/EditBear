using System.Runtime.ExceptionServices;
using EditBear.FileEdits;

namespace EditBear.Focus;

internal class FocusUseCase
{
    public FocusResult Execute(DirectoryInfo directory, FocusTerms terms)
    {
        var result = new FocusResult();
        var perFile = terms.FromDescription ? 12 : 4;
        var implementation = new List<FocusExcerpt>();
        var tests = new List<FocusExcerpt>();
        var sources = SourceFiles.Enumerate(directory, scope: SourceScope.Checkout);
        foreach (var batch in sources.Chunk(Environment.ProcessorCount))
        {
            var matches = new List<FocusExcerpt>?[batch.Length];
            var errors = SourceFiles.AnalyzeInParallel(batch.Length, index =>
            {
                var file = batch[index];
                var source = SourceFiles.ReadIfSupported(file.FullName);
                if (source == null)
                {
                    return;
                }

                var isTest = IsTest(file, directory);
                var excerpts = FocusSource.Excerpts(file, source, terms, isTest);
                matches[index] = Best(excerpts, perFile);
            });

            for (var index = 0; index < batch.Length; index++)
            {
                if (errors[index] is { } error)
                {
                    ExceptionDispatchInfo.Throw(error);
                }

                // An excerpt search can use the other files. Checked edits still require full coverage
                if (matches[index] is not { } excerpts)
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
        result.Matches = Select(implementation, maximumCharacters: 4200, maximumSections: 5);
        var examples = Select(tests, maximumCharacters: 2200, maximumSections: 3);
        result.Matches.AddRange(examples);
        return result;
    }

    private static void WeighTerms(List<FocusExcerpt> excerpts)
    {
        // Terms repeated in nearly every file give little evidence about which method to show
        const int negativeNumberScore = 11;
        const int maximumContextScore = 10;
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
            var exactNumber = literal && !item.IsTest ? negativeNumberScore : 0;
            item.Weight = local + Math.Min(context, maximumContextScore) + file / 4 + name + exactNumber;
        }
    }

    private static bool IsTest(FileInfo file, DirectoryInfo root)
    {
        if (SourceFiles.IsTestFile(file))
        {
            return true;
        }

        for (var folder = file.Directory; folder != null; folder = folder.Parent)
        {
            if (SourceFiles.IsTestDirectory(folder.Name))
            {
                return true;
            }

            if (folder.FullName == root.FullName)
            {
                break;
            }
        }

        return false;
    }

    private static void Keep(List<FocusExcerpt> candidates, FocusExcerpt match)
    {
        // Bound retained snippets during a checkout-wide search for a common name
        const int retained = 256;
        candidates.Add(match);
        if (candidates.Count >= retained * 2)
        {
            var best = Rank(candidates).Take(retained).ToList();
            candidates.Clear();
            candidates.AddRange(best);
        }
    }

    private static List<FocusExcerpt> Best(IEnumerable<FocusExcerpt> excerpts, int limit)
    {
        const int batchSize = 64;
        var best = new List<FocusExcerpt>();
        foreach (var batch in excerpts.Chunk(batchSize))
        {
            var candidates = best.Concat(batch);
            best = Rank(candidates).Take(limit).ToList();
        }

        return best;
    }

    private static IOrderedEnumerable<FocusExcerpt> Rank(IEnumerable<FocusExcerpt> matches)
    {
        return matches.OrderByDescending(match => match.Relevance)
            .ThenByDescending(match => match.Declaration)
            .ThenByDescending(match => match.FileMatches.Count);
    }

    private static List<FocusExcerpt> Select(List<FocusExcerpt> matches, int maximumCharacters, int maximumSections)
    {
        var selected = new List<FocusExcerpt>();
        var remaining = maximumCharacters;
        var seen = new HashSet<string>();
        var ranked = Rank(matches).ToList();
        while (selected.Count < maximumSections)
        {
            var fitting = ranked.Where(item => item.Path.Length + item.Text.Length + item.Context.Length <= remaining);
            var next = fitting.OrderByDescending(item => item.Relevance + 3 * item.Matches.Count(term => !seen.Contains(term)))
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
