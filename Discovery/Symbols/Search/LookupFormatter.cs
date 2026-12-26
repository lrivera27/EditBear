using System.Text;

namespace EditBear.Discovery.Symbols;

public class LookupFormatter
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public void WriteTotal(StringBuilder output, string selector, int count, int? memberCount)
    {
        var qualified = selector.Contains('.');
        var label = qualified ? "bound references" : "name candidates";

        if (qualified && memberCount != null && selector.IndexOfAny(['*', '?']) >= 0)
        {
            label += $" across {memberCount} members";
        }

        output.AppendLine($"{selector} {label}: {count}");
    }

    public void WriteHits(StringBuilder output, List<NameHit> hits, bool callers)
    {
        NameHit? previous = null;

        foreach (var group in ConsecutiveHits(hits, callers))
        {
            var first = group[0];
            var context = first.Caller == null ? string.Empty : $" in {first.Caller}";

            if (group.Count < MinimumGroup)
            {
                WriteIndividualHits(output, group, previous, context);
            }
            else
            {
                WriteGroup(output, group, previous, context);
            }

            previous = group[^1];
        }
    }

    private IEnumerable<List<NameHit>> ConsecutiveHits(List<NameHit> hits, bool callers)
    {
        var start = 0;

        while (start < hits.Count)
        {
            var first = hits[start];
            var end = start + 1;

            var limit = callers ? 1 : MaximumGroup;

            while (end < hits.Count && end - start < limit && SameGroup(first, hits[end]))
            {
                end++;
            }

            yield return hits[start..end];
            start = end;
        }
    }

    private bool SameGroup(NameHit first, NameHit next)
    {
        return next.Kind == first.Kind && next.Caller == first.Caller;
    }

    private void WriteIndividualHits(
        StringBuilder output,
        List<NameHit> hits,
        NameHit? previous,
        string context)
    {
        foreach (var hit in hits)
        {
            var same = previous?.File == hit.File;
            var prefix = same ? $"  {hit.Kind} " : $"{hit.Kind} {hit.File}:";
            var repeated = same && previous?.Caller == hit.Caller && previous?.Snippet == hit.Snippet;
            var snippet = repeated || hit.Snippet == null ? string.Empty : $"  {hit.Snippet}";
            output.AppendLine($"{prefix}{hit.Line}{context}{snippet}");
            previous = hit;
        }
    }

    private void WriteGroup(
        StringBuilder output,
        List<NameHit> group,
        NameHit? previous,
        string context)
    {
        var first = group[0];

        if (first.File == group[^1].File)
        {
            var prefix = previous?.File == first.File ? $"  {first.Kind} " : $"{first.Kind} {first.File}:";
            var numbers = group.Select(hit => hit.Line);
            output.AppendLine($"{prefix}{string.Join(',', numbers)}{context}");
        }
        else
        {
            output.AppendLine($"{first.Kind}{context}");

            foreach (var file in group.GroupBy(hit => hit.File))
            {
                var numbers = file.Select(hit => hit.Line);
                output.AppendLine($" {file.Key}:{string.Join(',', numbers)}");
            }
        }
    }
}
