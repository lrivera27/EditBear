using System.Globalization;
using System.Text.RegularExpressions;

namespace EditBear.Writing;

public class ChangeReport
{
    private const int MinimumGroup = 3;
    private const string NumberedName = @"^([^0-9]*)(0|[1-9][0-9]*)([^0-9]*)$";
    private const string PaddedName = @"^([^0-9]*)0+([0-9]+)([^0-9]*)$";

    public string Summary(string action, int fileCount, TimeSpan elapsed)
    {
        var unit = fileCount == 1 ? "file" : "files";
        var milliseconds = (long)elapsed.TotalMilliseconds;
        var time = milliseconds == 0 ? "<1" : milliseconds.ToString(CultureInfo.InvariantCulture);

        return $"🐻 EditBear {action}. Verified {fileCount} {unit} in {time} ms.";
    }

    public string WriteStatus(WriteOutcome outcome)
    {
        if (outcome.Error == null)
            return "Verified";

        return outcome.Replaced ? "Unverified" : "Write failed";
    }

    public IEnumerable<string> WriteDetails(string root, List<WriteOutcome>? outcomes)
    {
        foreach (var outcome in outcomes ?? [])
        {
            var status = WriteStatus(outcome);
            var path = Path.GetRelativePath(root, outcome.Path);

            yield return $"{status} {path}";
        }
    }

    public List<string> Paths(List<string> paths, bool preview, bool compact)
    {
        var verb = preview ? "Would change" : "Changed";

        if (!compact || paths.Count < MinimumGroup)
            return paths.ConvertAll(path => $"{verb} {path}");

        var byDirectory = GroupByDirectory(paths, verb);
        var byFile = GroupByFile(paths, verb);

        if (byFile == null)
            return byDirectory;

        return byFile.Sum(line => line.Length) < byDirectory.Sum(line => line.Length) ? byFile : byDirectory;
    }

    public IEnumerable<string> WithDiff(List<string> paths, List<SourceChange> changes)
    {
        var diff = new LineDiff();

        return changes.SelectMany((change, index) => diff
            .Lines(change)
            .Prepend(paths[index]));
    }

    private List<string> GroupByDirectory(List<string> paths, string verb)
    {
        var byDirectory = new List<string>();

        foreach (var group in paths.GroupBy(path => new { Directory = Path.GetDirectoryName(path), Extension = Path.GetExtension(path) }))
        {
            var stems = group
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .ToList();

            if (stems.Count < MinimumGroup || stems.Any(Unsafe))
            {
                var lines = group.Select(path => $"{verb} {path}");
                byDirectory.AddRange(lines);

                continue;
            }

            var location = string.IsNullOrEmpty(group.Key.Directory) ? string.Empty : $" in {group.Key.Directory}";
            byDirectory.Add($"{verb} {group.Key.Extension} files{location}");
            byDirectory.Add("  " + CompactNames(stems));
        }

        return byDirectory;
    }

    private List<string>? GroupByFile(List<string> paths, string verb)
    {
        var normalized = paths
            .Select(path => path.Replace('\\', '/'))
            .ToList();

        if (normalized.Any(path => path.StartsWith('/')))
            return null;

        var byFile = new List<string>();

        foreach (var group in normalized.GroupBy(path => path[(path.IndexOf('/') + 1)..]))
        {
            if (group.Any(path => !path.Contains('/')))
            {
                var lines = group.Select(path => $"{verb} {path}");
                byFile.AddRange(lines);

                continue;
            }

            var folders = group
                .Select(path => path[..path.IndexOf('/')])
                .ToList();

            if (folders.Count < MinimumGroup || folders.Any(Unsafe))
                return null;

            byFile.Add($"{verb} {group.Key} in folders");
            byFile.Add("  " + CompactNames(folders));
        }

        return byFile;
    }

    private bool Unsafe(string name)
    {
        return string.IsNullOrEmpty(name) || name.Any(c => char.IsWhiteSpace(c) || c is '{' or '}' or ':');
    }

    private string CompactNames(List<string> names)
    {
        // Keep Order1 and Order01 in request order when both spellings are present
        if (HasPaddedAlias(names))
            return string.Join(" ", names);

        var groups = names
            .GroupBy(Series)
            .Select(FormatSeries);

        return string.Join(" ", groups);
    }

    private bool HasPaddedAlias(List<string> names)
    {
        HashSet<string>? exact = null;

        foreach (var name in names)
        {
            if (!name.Contains('0'))
                continue;

            var match = Regex.Match(name, PaddedName);

            if (!match.Success)
                continue;

            exact ??= names.ToHashSet(StringComparer.Ordinal);
            var unpadded = match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value;

            if (exact.Contains(unpadded))
                return true;
        }

        return false;
    }

    private string Series(string name)
    {
        var match = Regex.Match(name, NumberedName);

        return match.Success ? $"{match.Groups[1].Value}{{}}{match.Groups[3].Value}" : name;
    }

    private string FormatSeries(IGrouping<string, string> group)
    {
        var names = group.ToList();
        var numbers = new List<int>();
        var first = Regex.Match(names[0], NumberedName);
        var prefix = first.Groups[1].Value;
        var suffix = first.Groups[3].Value;

        foreach (var name in names)
        {
            var match = Regex.Match(name, NumberedName);

            if (!match.Success || match.Groups[1].Value != prefix || match.Groups[3].Value != suffix
                || !int.TryParse(match.Groups[2].Value, out var value))
                return string.Join(" ", names);

            numbers.Add(value);
        }

        numbers.Sort();
        var parts = new List<string>();

        for (var start = 0; start < numbers.Count;)
        {
            var last = EndOfRun(numbers, start);

            if (last - start + 1 >= MinimumGroup)
            {
                parts.Add($"{prefix}{{{numbers[start]}..{numbers[last]}}}{suffix}");
                start = last + 1;

                continue;
            }

            parts.Add($"{prefix}{numbers[start]}{suffix}");
            start++;
        }

        return parts.Count == numbers.Count ? string.Join(" ", names) : string.Join(" ", parts);
    }

    private int EndOfRun(List<int> numbers, int start)
    {
        var last = start;

        while (last + 1 < numbers.Count && (long)numbers[last] + 1 == numbers[last + 1])
        {
            last++;
        }

        return last;
    }
}
