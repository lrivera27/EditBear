using EditBear.EditSource;
using EditBear.FileEdits;

namespace EditBear.Reporting;

internal static class FileEditReport
{
    private const int MinimumGroupSize = 3;

    public static int PrintEdits(EditSourceResult edit, bool preview, string? summary, bool grouped, bool details)
    {
        var files = edit.Files;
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

        if (preview && !details && !grouped && files.Succeeded && SharedPattern(edit.Requests) is { } pattern)
        {
            var count = WriteSummary.Count(pattern.MatchedMethods.Count, "method");
            Console.WriteLine($"Each file matched {count} for '{pattern.Scope}'.");
        }
        else if ((preview || details) && files.Succeeded)
        {
            PrintMatches(edit.Requests, details);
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
        var paths = result.ChangedFilePaths.Select(file => Path.GetRelativePath(baseDirectory, file));
        if (!preview && summary != null && result.ChangedFilePaths.Count >= MinimumGroupSize)
        {
            var all = paths.ToList();
            paths = GroupPaths(all);
        }

        foreach (var path in paths)
        {
            Console.WriteLine($"{label} {path}");
        }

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

    // Compress only the verified paths. Never imply that an unlisted file was changed
    private static IEnumerable<string> GroupPaths(List<string> paths)
    {
        if (SharedSource(paths) is { } shared)
        {
            yield return shared;
            yield break;
        }

        foreach (var directory in paths.GroupBy(path => Path.GetDirectoryName(path)))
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

                var labels = names.GroupBy(SeriesPrefix).Select(FormatSeries);
                yield return $"{group.Key} files{location}{Environment.NewLine}  {string.Join(" ", labels)}";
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

        var folders = paths.Select(path => path[..^common.Length]);
        var labels = folders.GroupBy(SeriesPrefix).Select(FormatSeries);
        return $"{common[1..]} in folders{Environment.NewLine}  {string.Join(" ", labels)}";
    }

    private static string SeriesPrefix(string name)
    {
        var end = name.Length;
        while (end > 0 && char.IsAsciiDigit(name[end - 1]))
        {
            end--;
        }

        return name[..end];
    }

    private static string FormatSeries(IGrouping<string, string> files)
    {
        var prefix = files.Key;
        if (prefix.Length == 0 || files.Count() < MinimumGroupSize)
        {
            return string.Join(" ", files);
        }

        // Only compress an exact, unpadded sequence. Discovery order can put Item10 before Item2
        var numbers = new HashSet<int>();
        foreach (var name in files)
        {
            var digits = name.AsSpan(prefix.Length);
            if (digits.Length > 1 && digits[0] == '0' || !int.TryParse(digits, out var number) || !numbers.Add(number))
            {
                return string.Join(" ", files);
            }
        }

        var first = numbers.Min();
        var last = numbers.Max();
        return last - first == numbers.Count - 1 ? $"{prefix}{{{first}..{last}}}" : string.Join(" ", files);
    }
}
