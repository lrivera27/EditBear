using Microsoft.CodeAnalysis.Text;

namespace EditBear.Writing;

public class LineDiff
{
    // A triangular trace of 513 rows uses about half a MiB of integer offsets
    private const int MaxEdits = 512;

    public IEnumerable<string> Lines(SourceChange change)
    {
        var original = Split(change.Original ?? "");
        var proposed = Split(change.Text);
        var common = SharedEnding(original, proposed);
        original.RemoveRange(original.Count - common, common);
        proposed.RemoveRange(proposed.Count - common, common);
        var matches = MatchLines(original, proposed);
        var before = 0;
        var after = 0;

        while (before < original.Count || after < proposed.Count)
        {
            var same = before < original.Count && after < proposed.Count && original[before] == proposed[after];

            if (same)
            {
                before++;
                after++;

                continue;
            }

            var match = matches?.Pop() ?? NextMatch(original, proposed, before, after);
            var removed = original.GetRange(before, match.Before - before);
            var added = proposed.GetRange(after, match.After - after);
            var oldRange = Range(before, removed.Count);
            var newRange = Range(after, added.Count);

            yield return $"@@ -{oldRange} +{newRange} @@";

            var endings = removed
                .Concat(added)
                .Select(Ending)
                .Distinct()
                .Skip(1)
                .Any();
            var oldLines = Render(removed, "-", endings);
            var newLines = Render(added, "+", endings);

            foreach (var line in oldLines.Concat(newLines))
            {
                yield return line;
            }

            before = match.Before;
            after = match.After;
        }
    }

    private List<string> Split(string text)
    {
        var source = SourceText.From(text);

        return source.Lines
            .Where(line => line.EndIncludingLineBreak > line.Start)
            .Select(line => text[line.Start..line.EndIncludingLineBreak])
            .ToList();
    }

    private int SharedEnding(List<string> original, List<string> proposed)
    {
        var limit = Math.Min(original.Count, proposed.Count);
        var count = 0;

        while (count < limit && original[^(count + 1)] == proposed[^(count + 1)])
        {
            count++;
        }

        return count;
    }

    private Stack<LineMatch>? MatchLines(List<string> original, List<string> proposed)
    {
        if (Math.Abs(original.Count - proposed.Count) > MaxEdits)
            return null;

        // Myers' shortest edit path, indexed by deletions within each edit distance
        var trace = new List<int[]>();

        for (var distance = 0; distance <= MaxEdits; distance++)
        {
            var row = FurthestMatches(original, proposed, trace);
            trace.Add(row);
            var difference = original.Count - proposed.Count;
            var removed = distance + difference;

            if (removed < 0 || removed % 2 != 0 || removed / 2 >= row.Length)
                continue;

            if (row[removed / 2] == original.Count)
                return TraceMatches(trace, original.Count, proposed.Count);
        }

        return null;
    }

    private int[] FurthestMatches(List<string> original, List<string> proposed, List<int[]> trace)
    {
        var distance = trace.Count;
        var row = new int[distance + 1];

        for (var removed = 0; removed <= distance; removed++)
        {
            var before = distance == 0 ? 0 : AfterEdit(trace[^1], removed);
            var after = before + distance - 2 * removed;

            while (before < original.Count && after < proposed.Count && original[before] == proposed[after])
            {
                before++;
                after++;
            }

            row[removed] = before;
        }

        return row;
    }

    private int AfterEdit(int[] previous, int removed)
    {
        if (Delete(previous, removed))
            return previous[removed - 1] + 1;

        return previous[removed];
    }

    private bool Delete(int[] previous, int removed)
    {
        if (removed == 0)
            return false;

        return removed == previous.Length || previous[removed - 1] >= previous[removed];
    }

    private Stack<LineMatch> TraceMatches(List<int[]> trace, int before, int after)
    {
        var matches = new Stack<LineMatch>();
        matches.Push(new LineMatch { Before = before, After = after });
        var removed = (trace.Count - 1 + before - after) / 2;

        for (var distance = trace.Count - 1; distance > 0; distance--)
        {
            var previous = trace[distance - 1];
            var start = AfterEdit(previous, removed);
            var next = start + distance - 2 * removed;

            if (start < before)
                matches.Push(new LineMatch { Before = start, After = next });

            if (Delete(previous, removed))
                removed--;

            before = previous[removed];
        }

        return matches;
    }

    private LineMatch NextMatch(List<string> original, List<string> proposed, int before, int after)
    {
        if (before == original.Count || after == proposed.Count)
            return new LineMatch { Before = original.Count, After = proposed.Count };

        var oldLines = new Dictionary<string, int>(StringComparer.Ordinal);
        var newLines = new Dictionary<string, int>(StringComparer.Ordinal);
        var remaining = Math.Max(original.Count - before, proposed.Count - after);

        // Search both sides together so a large replacement needs no quadratic table
        for (var offset = 0; offset < remaining; offset++)
        {
            var left = before + offset;
            var right = after + offset;
            var oldLine = left < original.Count ? original[left] : null;
            var newLine = right < proposed.Count ? proposed[right] : null;

            if (oldLine != null && newLines.TryGetValue(oldLine, out var next))
                return new LineMatch { Before = left, After = next };

            if (newLine != null && oldLines.TryGetValue(newLine, out var previous))
                return new LineMatch { Before = previous, After = right };

            if (oldLine == newLine)
                return new LineMatch { Before = left, After = right };

            if (oldLine != null)
                oldLines.TryAdd(oldLine, left);

            if (newLine != null)
                newLines.TryAdd(newLine, right);
        }

        return new LineMatch { Before = original.Count, After = proposed.Count };
    }

    private string Range(int start, int count)
    {
        return count switch
        {
            0 => $"{start},0",
            1 => $"{start + 1}",
            _ => $"{start + 1},{count}"
        };
    }

    private string Ending(string line)
    {
        if (line.EndsWith("\r\n", StringComparison.Ordinal))
            return "\r\n";

        return line[^1] is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029' ? line[^1..] : "";
    }

    private IEnumerable<string> Render(List<string> lines, string prefix, bool showEndings)
    {
        foreach (var line in lines)
        {
            var ending = Ending(line);
            var content = line[..^ending.Length];
            var text = VisibleWhitespace(content);
            var suffix = showEndings ? Marker(ending) : "";

            yield return prefix + text + suffix;

            if (ending.Length == 0)
                yield return @"\ No newline at end of file";
        }
    }

    private string VisibleWhitespace(string line)
    {
        var content = line.TrimEnd(' ', '\t');
        var trailing = line[content.Length..]
            .Replace(' ', '␠')
            .Replace('\t', '⇥');

        var safe = System.Text.RegularExpressions.Regex.Replace(content, @"[\x00-\x08\x0B-\x1F\x7F-\x9F]",
            match => $"\\u{(int)match.Value[0]:X4}");

        return safe + trailing;
    }

    private string Marker(string ending)
    {
        return ending switch
        {
            "\r\n" => "␍␊",
            "\r" => "␍",
            "\n" => "␊",
            "" => "",
            _ => $"\\u{(int)ending[0]:X4}"
        };
    }
}
