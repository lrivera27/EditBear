namespace EditBear.EditSource;

internal class ResolveEditTargetsUseCase
{
    public List<EditSourceRequest> Execute(IReadOnlyList<EditSourceGroup> groups, out string error)
    {
        error = string.Empty;
        var requests = new OrderedDictionary<string, EditSourceRequest>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (!TryResolvePaths(group.Paths, out var files, out error))
            {
                return [];
            }

            if (group.Changes.Any(change => change.FileCounts.Count > 0 && change.FileCounts.Count != files.Count))
            {
                error = $"Supply one replacement count or one per resolved file ({files.Count}).";
                return [];
            }

            // --next can refine an earlier selection. Never apply a single group twice.
            var groupPaths = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < files.Count; index++)
            {
                var path = files[index];
                if (!groupPaths.Add(path))
                {
                    error = $"'{path}' is affected by multiple steps in the same group.";
                    return [];
                }

                if (!requests.TryGetValue(path, out var request))
                {
                    request = new EditSourceRequest { SourcePath = path };
                    requests.Add(path, request);
                }

                foreach (var change in group.Changes)
                {
                    request.Changes.Add(change.ForFile(index));
                }
            }
        }

        return requests.Values.ToList();
    }

    private static bool TryResolvePaths(List<string> paths, out List<string> files, out string error)
    {
        files = [];
        error = string.Empty;
        var options = new EnumerationOptions { IgnoreInaccessible = false };
        try
        {
            foreach (var path in paths)
            {
                var pattern = Path.GetFileName(path);
                if (!pattern.Contains('*') && !pattern.Contains('?'))
                {
                    files.Add(Path.GetFullPath(path));
                    continue;
                }

                // Only expand the filename. Never search subdirectories implicitly
                var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                var matches = Directory.EnumerateFiles(directory, pattern, options).Order(StringComparer.Ordinal).ToList();
                if (matches.Count == 0)
                {
                    error = $"No files matched '{path}'.";
                    return false;
                }

                files.AddRange(matches);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = $"Could not resolve edit paths. {exception.Message}";
            return false;
        }
    }
}
