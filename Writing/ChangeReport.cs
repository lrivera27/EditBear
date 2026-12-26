using System.Globalization;
using System.Text.RegularExpressions;

namespace EditBear.Writing;

public class ChangeReport
{
    private const int MinimumGroup = 3;
    private const string NumberedName = @"^([^0-9]*)(0|[1-9][0-9]*)([^0-9]*)$";

    public string Summary(string action, int fileCount, TimeSpan elapsed)
    {
        var unit = fileCount == 1 ? "file" : "files";
        var milliseconds = (long)elapsed.TotalMilliseconds;
        var time = milliseconds == 0 ? "<1" : milliseconds.ToString(CultureInfo.InvariantCulture);
        return $"🐻 EditBear {action}. Verified {fileCount} {unit} in {time} ms.";
    }

    public List<string> Paths(List<string> paths, bool preview, bool compact)
    {
        var verb = preview ? "Would change" : "Changed";
        var expanded = paths.Select(path => $"{verb} {path}").ToList();
        if (!compact || paths.Count < MinimumGroup)
        {
            return expanded;
        }

        var byDirectory = new List<string>();
        foreach (var group in paths.GroupBy(path => new { Directory = Path.GetDirectoryName(path), Extension = Path.GetExtension(path) }))
        {
            var stems = group.Select(path => Path.GetFileNameWithoutExtension(path)).ToList();
            if (stems.Count < MinimumGroup || stems.Any(Unsafe))
            {
                byDirectory.AddRange(group.Select(path => $"{verb} {path}"));
                continue;
            }

            var location = string.IsNullOrEmpty(group.Key.Directory) ? string.Empty : $" in {group.Key.Directory}";
            byDirectory.Add($"{verb} {group.Key.Extension} files{location}");
            byDirectory.Add("  " + CompactNames(stems));
        }

        var normalized = paths.Select(path => path.Replace('\\', '/')).ToList();
        if (normalized.Any(path => path.StartsWith('/')))
        {
            return byDirectory;
        }

        var byFile = new List<string>();
        foreach (var group in normalized.GroupBy(path => path[(path.IndexOf('/') + 1)..]))
        {
            if (group.Any(path => !path.Contains('/')))
            {
                byFile.AddRange(group.Select(path => $"{verb} {path}"));
                continue;
            }

            var folders = group.Select(path => path[..path.IndexOf('/')]).ToList();
            if (folders.Count < MinimumGroup || folders.Any(Unsafe))
            {
                return byDirectory;
            }

            byFile.Add($"{verb} {group.Key} in folders");
            byFile.Add("  " + CompactNames(folders));
        }

        return byFile.Sum(line => line.Length) < byDirectory.Sum(line => line.Length) ? byFile : byDirectory;
    }

    private bool Unsafe(string name)
    {
        return string.IsNullOrEmpty(name) || name.Any(c => char.IsWhiteSpace(c) || c is '{' or '}' or ':');
    }

    private string CompactNames(List<string> names)
    {
        var groups = names.GroupBy(Series).Select(group => FormatSeries(group.ToList()));

        return string.Join(" ", groups);
    }

    private string Series(string name)
    {
        var match = Regex.Match(name, NumberedName);

        return match.Success ? $"{match.Groups[1].Value}{{}}{match.Groups[3].Value}" : name;
    }

    private string FormatSeries(List<string> names)
    {
        var numbers = new List<int>();
        var first = Regex.Match(names[0], NumberedName);
        var prefix = first.Groups[1].Value;
        var suffix = first.Groups[3].Value;
        foreach (var name in names)
        {
            var match = Regex.Match(name, NumberedName);
            if (!match.Success || match.Groups[1].Value != prefix || match.Groups[3].Value != suffix
                || !int.TryParse(match.Groups[2].Value, out var value))
            {
                return string.Join(" ", names);
            }

            numbers.Add(value);
        }

        numbers.Sort();
        var parts = new List<string>();
        for (var start = 0; start < numbers.Count;)
        {
            var last = start;
            while (last + 1 < numbers.Count && (long)numbers[last] + 1 == numbers[last + 1])
            {
                last++;
            }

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
}
