namespace EditBear.Discovery;

public class ReportDefinitionsUseCase(TextWriter output) : IUseCase<ReportDefinitionsRequest, Unit>
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public Result<Unit> Execute(ReportDefinitionsRequest request)
    {
        var query = request.Query;
        var scan = request.Scan;
        var failure = scan.Error == null ? null : new Result<Unit>.Failure($"Search incomplete. {scan.Error}");

        // An incomplete search can only report locations for the first requested name
        if (failure != null && (query.CountOnly || query.Names.Count == 0))
        {
            return failure;
        }

        // Report definitions in the requested name order
        foreach (var name in query.Names)
        {
            var matches = scan.Matches[name];

            // Show available locations even when the search stopped early
            var lines = query.CountOnly ? [] : FormatLocations(matches.Locations);

            foreach (var line in lines)
            {
                output.WriteLine(line);
            }

            if (failure != null)
            {
                return failure;
            }

            // Only a complete search has a reliable total
            output.WriteLine($"{name} name candidates: {matches.Count}");
        }

        return new Result<Unit>.Success(Unit.Value);
    }

    private IEnumerable<string> FormatLocations(List<DefinitionLocation> matches)
    {
        var previousPath = string.Empty;
        var start = 0;

        while (start < matches.Count)
        {
            var group = GetNextGroup(matches, start);
            var lines = FormatGroup(group, previousPath);

            foreach (var line in lines)
            {
                yield return line;
            }

            previousPath = group[^1].Path;
            start += group.Count;
        }
    }

    private List<DefinitionLocation> GetNextGroup(List<DefinitionLocation> matches, int start)
    {
        var method = matches[start].Method;
        var end = start + 1;

        while (end < matches.Count && end - start < MaximumGroup && matches[end].Method == method)
        {
            end++;
        }

        return matches.GetRange(start, end - start);
    }

    private IEnumerable<string> FormatGroup(List<DefinitionLocation> group, string previousPath)
    {
        var method = group[0].Method;
        var suffix = method == null ? string.Empty : $" in {method}";

        if (group.Count < MinimumGroup)
        {
            return FormatIndividualLocations(group, previousPath, suffix);
        }

        if (group[0].Path == group[^1].Path)
        {
            return [FormatSingleFileGroup(group, previousPath, suffix)];
        }

        return FormatMultipleFileGroup(group, suffix);
    }

    private IEnumerable<string> FormatIndividualLocations(
        List<DefinitionLocation> group,
        string precedingPath,
        string suffix)
    {
        var previousPath = precedingPath;

        foreach (var match in group)
        {
            yield return FormatLine(match.Path, previousPath, $"{match.Line}", suffix);

            previousPath = match.Path;
        }
    }

    private string FormatSingleFileGroup(List<DefinitionLocation> group, string previousPath, string suffix)
    {
        var lines = group.Select(match => match.Line);

        return FormatLine(group[0].Path, previousPath, string.Join(",", lines), suffix);
    }

    private IEnumerable<string> FormatMultipleFileGroup(List<DefinitionLocation> group, string suffix)
    {
        yield return $"Definition{suffix}";

        foreach (var file in group.GroupBy(match => match.Path))
        {
            var lines = file.Select(match => match.Line);

            yield return $" {file.Key}:{string.Join(",", lines)}";
        }
    }

    private string FormatLine(string path, string previousPath, string lines, string suffix)
    {
        var prefix = path == previousPath ? "  Definition " : $"Definition {path}:";

        return $"{prefix}{lines}{suffix}";
    }
}
