using EditBear.FileEdits;

namespace EditBear.Reporting;

internal static class FileEditReport
{
    private const int MinimumGroupSize = 3;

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
            paths = GroupPaths(paths);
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

    // Print the directory and extension once. Never imply that an unlisted file was changed
    private static IEnumerable<string> GroupPaths(IEnumerable<string> paths)
    {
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
