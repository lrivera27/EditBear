namespace EditBear.Reporting;

internal static class NumberedPaths
{
    private const string Slot = "{}";
    private const int MinimumRun = 3;

    public static string Format(List<string> names)
    {
        var labels = names.GroupBy(Template).Select(FormatSeries);
        return string.Join(" ", labels);
    }

    private static string Template(string name)
    {
        // Group on the last run of digits. Literal braces are excluded before grouping paths
        var end = name.Length;
        while (end > 0 && !char.IsAsciiDigit(name[end - 1]))
        {
            end--;
        }

        var start = end;
        while (start > 0 && char.IsAsciiDigit(name[start - 1]))
        {
            start--;
        }

        return start == 0 ? name : name[..start] + Slot + name[end..];
    }

    private static string FormatSeries(IGrouping<string, string> files)
    {
        var start = files.Key.IndexOf(Slot, StringComparison.Ordinal);
        if (start <= 0 || files.Count() < MinimumRun)
        {
            return string.Join(" ", files);
        }

        var prefix = files.Key[..start];
        var suffix = files.Key[(start + Slot.Length)..];
        var numbers = new HashSet<int>();
        foreach (var name in files)
        {
            var digits = name.AsSpan(start, name.Length - start - suffix.Length);
            if (digits.Length > 1 && digits[0] == '0' || !int.TryParse(digits, out var number) || !numbers.Add(number))
            {
                return string.Join(" ", files);
            }
        }

        // Discovery can put Item10 before Item2. Keep the fast path for one unbroken sequence
        var first = numbers.Min();
        var last = numbers.Max();
        if (last - first == numbers.Count - 1)
        {
            return $"{prefix}{{{first}..{last}}}{suffix}";
        }

        var ordered = numbers.Order().ToList();
        return FormatRuns(ordered, prefix, suffix) ?? string.Join(" ", files);
    }

    private static string? FormatRuns(List<int> numbers, string prefix, string suffix)
    {
        var labels = new List<string>();
        var start = 0;
        while (start < numbers.Count)
        {
            var end = start + 1;
            while (end < numbers.Count && numbers[end] - numbers[end - 1] == 1)
            {
                end++;
            }

            if (end - start >= MinimumRun)
            {
                labels.Add($"{prefix}{{{numbers[start]}..{numbers[end - 1]}}}{suffix}");
                start = end;
                continue;
            }

            for (var index = start; index < end; index++)
            {
                labels.Add($"{prefix}{numbers[index]}{suffix}");
            }

            start = end;
        }

        // Preserve the original order when no range was shorter
        return labels.Count < numbers.Count ? string.Join(" ", labels) : null;
    }
}
