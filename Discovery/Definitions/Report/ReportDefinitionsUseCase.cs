namespace EditBear.Discovery;

public class ReportDefinitionsUseCase(TextWriter output)
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public void Execute(DefinitionsRequest request, DefinitionsResult result)
    {
        foreach (var name in request.Names)
        {
            var matches = result.Matches[name];
            if (!request.CountOnly)
            {
                WriteLocations(matches.Locations);
            }

            if (result.Error != null)
            {
                return;
            }

            output.WriteLine($"{name} name candidates: {matches.Count}");
        }
    }

    private void WriteLocations(List<DefinitionLocation> matches)
    {
        var previousPath = string.Empty;
        var start = 0;
        while (start < matches.Count)
        {
            var method = matches[start].Method;
            var end = start + 1;
            while (end < matches.Count && end - start < MaximumGroup && matches[end].Method == method)
            {
                end++;
            }

            var suffix = method == null ? "" : $" in {method}";
            var group = matches.GetRange(start, end - start);
            if (group.Count < MinimumGroup)
            {
                foreach (var match in group)
                {
                    WriteLine(match.Path, previousPath, $"{match.Line}", suffix);
                    previousPath = match.Path;
                }

                start = end;
                continue;
            }

            WriteGroup(group, previousPath, suffix);
            previousPath = group[^1].Path;
            start = end;
        }
    }

    private void WriteGroup(List<DefinitionLocation> group, string previousPath, string suffix)
    {
        if (group[0].Path == group[^1].Path)
        {
            var lines = group.Select(match => match.Line);
            WriteLine(group[0].Path, previousPath, string.Join(",", lines), suffix);
            return;
        }

        output.WriteLine($"Definition{suffix}");
        foreach (var file in group.GroupBy(match => match.Path))
        {
            var lines = file.Select(match => match.Line);
            output.WriteLine($" {file.Key}:{string.Join(",", lines)}");
        }
    }

    private void WriteLine(string path, string previousPath, string lines, string suffix)
    {
        var prefix = path == previousPath ? "  Definition " : $"Definition {path}:";
        output.WriteLine($"{prefix}{lines}{suffix}");
    }
}
