using EditBear.EditSource;
using EditBear.FileEdits;

namespace EditBear.Reporting;

internal static class FileEditReport
{
    private const int MinimumGroupSize = 3;

    public static int PrintEdits(
        EditSourceResult edit,
        bool preview,
        string? summary,
        bool grouped,
        EditReportStyle style)
    {
        var files = edit.Files;
        var details = style == EditReportStyle.Details;
        var directory = Environment.CurrentDirectory;
        if (!files.Succeeded && files.FailedSourceWrites.Count == 0 && files.ChangedFilePaths.Count == 0)
        {
            Console.Error.WriteLine(files.Error);
            if (grouped)
            {
                Console.Error.WriteLine("No groups applied.");
            }

            return 1;
        }

        if (grouped && preview && files.Succeeded && style == EditReportStyle.Compact
            && TryPrintGroups(edit.Requests, files.ChangedFilePaths, directory))
        {
            return 0;
        }

        var simplePreview = preview && !details && !grouped && files.Succeeded;
        var pattern = simplePreview ? SharedPattern(edit.Requests) : null;
        if (pattern != null)
        {
            var count = WriteSummary.Count(pattern.MatchedMethods.Count, "method");
            Console.WriteLine($"Each file matched {count} for '{pattern.Scope}'.");
        }
        else if ((preview || details) && files.Succeeded)
        {
            PrintMatches(edit.Requests, details);
        }

        if (simplePreview && style == EditReportStyle.Compact && CanGroupPreview(edit.Requests, pattern))
        {
            PrintPaths(files.ChangedFilePaths, directory, "Would change", group: true);
            var count = WriteSummary.Count(files.ChangedFilePaths.Count, "file");
            Console.WriteLine($"Previewed {count}.");
            return 0;
        }

        if (!details && files.Succeeded)
        {
            return Print(files, directory, preview, summary);
        }

        // Each source is written once, even when several groups contributed changes
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var changed = files.ChangedFilePaths.ToHashSet(comparer);
        var failed = files.FailedSourceWrites.ToHashSet(comparer);
        var output = files.Succeeded ? Console.Out : Console.Error;
        foreach (var request in edit.Requests)
        {
            var path = request.SourcePath;
            var replaced = changed.Contains(path);
            var writeFailed = failed.Contains(path);
            var status = EditStatus(preview, replaced, writeFailed);
            var relative = Path.GetRelativePath(directory, path);
            var changes = request.Changes.Where(change => change.Total == null || change.MatchedCount > 0).ToList();
            var count = WriteSummary.Count(changes.Count, "change");
            if (grouped)
            {
                var groups = changes.Select(change => change.GroupNumber).Distinct().ToList();
                var origin = groups.Count == 1 ? $"group {groups[0]}" : $"groups {string.Join(", ", groups)}";
                count += $" from {origin}";
            }

            output.WriteLine($"{status} {relative} ({count})");
            if (details)
            {
                PrintFileTotals(request, output);
            }
        }

        if (!files.Succeeded)
        {
            Console.Error.WriteLine(files.Error);
            return 1;
        }

        if (!preview && summary != null)
        {
            Console.WriteLine(summary);
        }

        return 0;
    }

    private static bool CanGroupPreview(List<EditSourceRequest> requests, SourceChange? pattern)
    {
        // A group has the same operations on every file. Keep the original order for positional counts
        if (requests.Count < MinimumGroupSize)
        {
            return false;
        }

        return requests[0].Changes.All(change => !NeedsFileOrder(change) && (!change.HasPattern || pattern != null));
    }

    private static bool NeedsFileOrder(SourceChange change)
    {
        return change.Total != null || change.FileCounts.Count > 0 || change.FileMethodCounts.Count > 0;
    }

    private static bool TryPrintGroups(
        List<EditSourceRequest> requests,
        List<string> files,
        string directory)
    {
        if (files.Count < MinimumGroupSize || !requests.Select(request => request.SourcePath).SequenceEqual(files, StringComparer.Ordinal))
        {
            return false;
        }

        // Keep pattern counts, repeated paths and positional selections beside the individual files
        foreach (var request in requests)
        {
            if (request.Changes.Count == 0 || request.Changes.Any(change => change.HasPattern
                || NeedsFileOrder(change) || change.GroupNumber != request.Changes[0].GroupNumber))
            {
                return false;
            }
        }

        var lines = new List<string>();
        var ordinaryLength = 0L;
        foreach (var group in requests.GroupBy(request => request.Changes[0].GroupNumber))
        {
            var paths = group.Select(request => Path.GetRelativePath(directory, request.SourcePath)).ToList();
            ordinaryLength += paths.Sum(path => (long)path.Length + "Would change ".Length + Environment.NewLine.Length);
            var labels = paths.Count >= MinimumGroupSize ? GroupPaths(paths) : paths;
            lines.AddRange(labels.Select(label => $"Group {group.Key}. Would change {label}"));
        }

        var count = WriteSummary.Count(files.Count, "file");
        lines.Add($"Previewed {count}.");
        var length = lines.Sum(line => (long)line.Length + Environment.NewLine.Length);
        if (length >= ordinaryLength)
        {
            return false;
        }

        foreach (var line in lines)
        {
            Console.WriteLine(line);
        }

        return true;
    }

    private static SourceChange? SharedPattern(List<EditSourceRequest> requests)
    {
        if (requests.Count < MinimumGroupSize || requests[0].Changes is not [{ HasPattern: true } first])
        {
            return null;
        }

        var count = first.MatchedMethods.Count;
        return requests.All(request => request.Changes is [var change]
            && change.Scope == first.Scope && change.MatchedMethods.Count == count) ? first : null;
    }

    private static void PrintFileTotals(EditSourceRequest request, TextWriter output)
    {
        foreach (var change in request.Changes)
        {
            if (change.Total is { } total)
            {
                output.WriteLine($"  {total.Label} matched {change.MatchedCount}");
            }
        }
    }

    internal static void PrintMatches(List<EditSourceRequest> requests, bool details = false)
    {
        foreach (var total in ReplacementTotal.Measure(requests))
        {
            var files = WriteSummary.Count(total.Files, "file");
            Console.WriteLine($"{total.Label} matched in {files}. Use --replace-total={total.Matches}.");
        }

        foreach (var request in requests)
        {
            foreach (var change in request.Changes.Where(item => item.HasPattern))
            {
                var path = Path.GetRelativePath(Environment.CurrentDirectory, request.SourcePath);
                var count = WriteSummary.Count(change.MatchedMethods.Count, "method");
                Console.WriteLine($"{path} matched {count} for '{change.Scope}'.");
                if (details)
                {
                    Console.WriteLine($"  {string.Join(" ", change.MatchedMethods)}");
                }
            }
        }
    }

    internal static string EditStatus(bool preview, bool replaced, bool writeFailed)
    {
        if (preview)
        {
            return "Would change";
        }

        if (writeFailed)
        {
            return replaced ? "Written but unverified" : "Write failed";
        }

        return replaced ? "Verified" : "No confirmed write";
    }

    public static int Print(
        FileEditResult result,
        string baseDirectory,
        bool preview,
        string? summary = null,
        string? verification = null,
        bool deletion = false)
    {
        var label = preview ? "Would change" : "Changed";
        if (deletion)
        {
            label = preview ? "Would delete" : "Deleted";
        }

        var group = !preview && summary != null && result.ChangedFilePaths.Count >= MinimumGroupSize;
        PrintPaths(result.ChangedFilePaths, baseDirectory, label, group);

        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        if (!preview)
        {
            var message = summary ?? verification ?? VerificationSummary(result.ChangedFilePaths.Count);
            Console.WriteLine(message);
        }

        return 0;
    }

    public static string VerificationSummary(int count)
    {
        var noun = count == 1 ? "file" : "files";
        return $"Verified {count} written {noun} against the plan.";
    }

    private static void PrintPaths(List<string> files, string baseDirectory, string label, bool group)
    {
        var paths = files.Select(file => Path.GetRelativePath(baseDirectory, file));
        if (group)
        {
            var all = paths.ToList();
            paths = GroupPaths(all);
        }

        foreach (var path in paths)
        {
            Console.WriteLine($"{label} {path}");
        }
    }

    // Compress only the exact paths from the plan or verified writes
    private static IEnumerable<string> GroupPaths(List<string> paths)
    {
        var directories = paths.GroupBy(path => Path.GetDirectoryName(path)).ToList();
        if (directories.Count == paths.Count)
        {
            return GroupFolders(paths);
        }

        var byDirectory = GroupByExtension(directories);
        if (directories.Count < MinimumGroupSize)
        {
            return byDirectory;
        }

        // Several --each groups can share the same folders. Compare only complete, shorter lists
        var shared = GroupFolders(paths).Take(directories.Count).ToList();
        if (shared.Count >= directories.Count)
        {
            return byDirectory;
        }

        var ordinary = byDirectory.ToList();
        var sharedLength = shared.Sum(path => (long)path.Length);
        var ordinaryLength = ordinary.Sum(path => (long)path.Length);
        return sharedLength < ordinaryLength ? shared : ordinary;
    }

    private static IEnumerable<string> GroupByExtension(List<IGrouping<string?, string>> directories)
    {
        foreach (var directory in directories)
        {
            var location = string.IsNullOrEmpty(directory.Key) ? string.Empty : $" in {directory.Key}";
            foreach (var group in directory.GroupBy(path => Path.GetExtension(path)))
            {
                var names = group.Select(path => Path.GetFileNameWithoutExtension(path)).ToList();
                if (names.Count < MinimumGroupSize || group.Key is not (".cs" or ".vb")
                    || names.Any(name => name.Length == 0 || name.Any(c => char.IsWhiteSpace(c) || c is '{' or '}')))
                {
                    foreach (var path in group)
                    {
                        yield return path;
                    }

                    continue;
                }

                var labels = NumberedPaths.Format(names);
                yield return $"{group.Key} files{location}{Environment.NewLine}  {labels}";
            }
        }
    }

    private static IEnumerable<string> GroupFolders(List<string> paths)
    {
        // Keep an --each run together when another group changes a different file
        var start = 0;
        while (start < paths.Count)
        {
            var name = Path.GetFileName(paths[start]);
            var end = start + 1;
            while (end < paths.Count && Path.GetFileName(paths[end]) == name)
            {
                end++;
            }

            var group = paths[start..end];
            start = end;
            if (group.Count >= MinimumGroupSize && SharedSource(group) is { } shared)
            {
                yield return shared;
                continue;
            }

            foreach (var path in group)
            {
                yield return path;
            }
        }
    }

    private static string? SharedSource(List<string> paths)
    {
        var first = paths[0];
        if (!SourceFiles.IsSource(first) || paths.Any(path => path.Any(c => char.IsWhiteSpace(c) || c is '{' or '}')))
        {
            return null;
        }

        // Compare complete path components so Store.cs cannot match SuperStore.cs
        var separator = first.LastIndexOf(Path.DirectorySeparatorChar);
        var common = string.Empty;
        while (separator > 0)
        {
            var suffix = first[separator..];
            if (!paths.All(path => path.Length > suffix.Length && path.EndsWith(suffix, StringComparison.Ordinal)))
            {
                break;
            }

            common = suffix;
            separator = first.LastIndexOf(Path.DirectorySeparatorChar, separator - 1);
        }

        if (common.Length == 0)
        {
            return null;
        }

        var folders = paths.Select(path => path[..^common.Length]).ToList();
        var labels = NumberedPaths.Format(folders);
        return $"{common[1..]} in folders{Environment.NewLine}  {labels}";
    }
}
