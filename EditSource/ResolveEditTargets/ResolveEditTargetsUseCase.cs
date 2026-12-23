namespace EditBear.EditSource;

internal class ResolveEditTargetsUseCase
{
    public EditTargets Execute(IReadOnlyList<EditSourceGroup> groups)
    {
        var requests = new OrderedDictionary<string, EditSourceRequest>(StringComparer.Ordinal);
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            if (groups.Count > 1)
            {
                foreach (var change in group.Changes)
                {
                    change.GroupNumber = index + 1;
                }
            }

            var error = ResolveGroup(group, requests);
            if (error.Length > 0)
            {
                var reason = groups.Count > 1 ? $"Group {index + 1}. {error}" : error;
                return new EditTargets { Error = reason };
            }
        }

        return new EditTargets { Requests = requests.Values.ToList() };
    }

    private static string ResolveGroup(
        EditSourceGroup group,
        OrderedDictionary<string, EditSourceRequest> requests)
    {
        var files = new List<string>();
        var options = new EnumerationOptions { IgnoreInaccessible = false };
        try
        {
            foreach (var path in group.Paths)
            {
                var pattern = Path.GetFileName(path);
                var fullPath = Path.GetFullPath(path);
                if (!pattern.Contains('*') && !pattern.Contains('?'))
                {
                    files.Add(fullPath);
                    continue;
                }

                // Only expand the filename. Never search subdirectories implicitly
                var directory = Path.GetDirectoryName(fullPath);
                if (directory == null)
                {
                    return $"No files matched '{path}'.";
                }

                var matches = Directory.EnumerateFiles(directory, pattern, options).Order(StringComparer.Ordinal).ToList();
                if (matches.Count == 0)
                {
                    return $"No files matched '{path}'.";
                }

                files.AddRange(matches);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not resolve edit paths. {exception.Message}";
        }

        return AddRequests(group, files, requests);
    }

    private static string AddRequests(
        EditSourceGroup group,
        List<string> files,
        OrderedDictionary<string, EditSourceRequest> requests)
    {
        if (group.Changes.Any(change => change.FileCounts.Count > 0 && change.FileCounts.Count != files.Count))
        {
            return $"Supply one replacement count or one per resolved file ({files.Count}).";
        }

        if (group.Changes.Any(change => change.FileMethodCounts.Count > 0 && change.FileMethodCounts.Count != files.Count))
        {
            return $"Supply one method count or one per resolved file ({files.Count}).";
        }

        if (group.Changes.Any(change => change.HasPattern && change.Operation == EditOperation.Rename)
            && files.Any(file => !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return "A method pattern with --rename requires C# files. Use an exact method for VB.";
        }

        // --next can refine an earlier selection. Never apply a single group twice.
        var groupPaths = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < files.Count; index++)
        {
            var path = files[index];
            if (!groupPaths.Add(path))
            {
                return $"'{path}' is affected by multiple steps in the same group.";
            }

            if (!requests.TryGetValue(path, out var request))
            {
                request = new EditSourceRequest { SourcePath = path };
                requests.Add(path, request);
            }

            foreach (var change in group.Changes)
            {
                var fileChange = change.ForFile(index);
                request.Changes.Add(fileChange);
            }
        }

        return string.Empty;
    }
}
