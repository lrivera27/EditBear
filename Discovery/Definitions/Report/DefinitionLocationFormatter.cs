namespace EditBear.Discovery;

public class DefinitionLocationFormatter
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public IEnumerable<string> FormatLocations(List<DefinitionLocation> matches)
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
