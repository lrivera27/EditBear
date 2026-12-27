namespace EditBear.Discovery;

public class SelectFocusExcerptsUseCase : IUseCase<FindFocusCandidatesResult, FocusResult>
{
    private const int ImplementationCharacters = 4200;
    private const int ImplementationSections = 5;
    private const int TestCharacters = 2200;
    private const int TestSections = 3;
    private const int MaximumContextCharacters = 240;
    private const int NewTermScore = 3;
    private const int NegativeNumberScore = 11;
    private const int MaximumContextScore = 10;
    private const int FileWeightDivisor = 4;

    public Result<FocusResult> Execute(FindFocusCandidatesResult candidates)
    {
        // Choose implementation excerpts that cover different search terms
        var implementation = Select(candidates.Implementation, candidates.FromDescription, ImplementationCharacters, ImplementationSections);

        // Reserve space for tests even when the implementation has many call sites
        var tests = Select(candidates.Tests, candidates.FromDescription, TestCharacters, TestSections);

        // Present implementation first and retain skipped-file diagnostics
        var result = new FocusResult
        {
            Matches = [.. implementation, .. tests],
            FirstSkippedFile = candidates.FirstSkippedFile,
            SkippedCount = candidates.SkippedCount
        };

        return new Result<FocusResult>.Success(result);
    }

    private IReadOnlyList<FocusExcerpt> Select(
        List<FocusCandidate> candidates,
        bool fromDescription,
        int remaining,
        int maximumSections)
    {
        if (candidates.Count == 0)
            return Array.Empty<FocusExcerpt>();

        var selected = new List<FocusExcerpt>();
        var seen = new HashSet<string>();
        var weights = fromDescription ? TermWeights(candidates) : null;
        var ranked = candidates
            .Select(item => new
            {
                Candidate = item,
                Excerpt = LimitContext(item.Excerpt),
                Score = item.Relevance + (weights == null ? 0 : ExcerptWeight(item, weights))
            })
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Candidate.Declaration)
            .ThenByDescending(item => item.Candidate.FileMatches.Count)
            .ToList();

        while (selected.Count < maximumSections)
        {
            var next = ranked
                .Where(item => CharacterCount(item.Excerpt) <= remaining)
                .OrderByDescending(item => item.Score + CoverageBonus(item.Candidate, seen))
                .FirstOrDefault();

            if (next == null)
                break;

            selected.Add(next.Excerpt);
            remaining -= CharacterCount(next.Excerpt);
            seen.UnionWith(next.Candidate.Matches);
            ranked.RemoveAll(item => Overlaps(item.Excerpt, next.Excerpt));
        }

        return selected;
    }

    private Dictionary<string, double> TermWeights(List<FocusCandidate> candidates)
    {
        // Terms repeated in nearly every file give little evidence about which method to show
        var files = candidates
            .DistinctBy(item => item.Excerpt.Path)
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

    private double ExcerptWeight(FocusCandidate item, Dictionary<string, double> weights)
    {
        var literal = item.Matches.Any(term => term.StartsWith('-'));
        var local = item.Matches.Sum(term => weights[term]);
        var context = item.Hints.Sum(term => weights[term]);
        var file = item.FileMatches.Sum(term => weights[term]);
        var name = item.NameMatches.Sum(term => weights[term]);
        var exactNumber = literal && !item.IsTest ? NegativeNumberScore : 0;

        return local + Math.Min(context, MaximumContextScore) + file / FileWeightDivisor + name + exactNumber;
    }

    private FocusExcerpt LimitContext(FocusExcerpt excerpt)
    {
        if (ContextLength(excerpt) <= MaximumContextCharacters)
            return excerpt;

        return new FocusExcerpt
        {
            Path = excerpt.Path,
            FirstLine = excerpt.FirstLine,
            LastLine = excerpt.LastLine,
            Text = excerpt.Text
        };
    }

    private int ContextLength(FocusExcerpt excerpt)
    {
        if (excerpt.TestType == null)
            return 0;

        // Include the brackets, separators and spaces printed alongside a test example
        var imports = excerpt.Imports;
        var names = imports.Sum(name => name.Length) + Math.Max(0, imports.Count - 1) * ", ".Length;

        return " []".Length + excerpt.TestType.Length + (names > 0 ? " | ".Length + names : 0);
    }

    private int CharacterCount(FocusExcerpt excerpt)
    {
        return excerpt.Path.Length + excerpt.Text.Length + ContextLength(excerpt);
    }

    private int CoverageBonus(FocusCandidate candidate, HashSet<string> seen)
    {
        var newTerms = candidate.Matches.Count(term => !seen.Contains(term));

        return NewTermScore * newTerms;
    }

    private bool Overlaps(FocusExcerpt candidate, FocusExcerpt selected)
    {
        return candidate.Path == selected.Path
            && candidate.FirstLine <= selected.LastLine
            && candidate.LastLine >= selected.FirstLine;
    }
}
