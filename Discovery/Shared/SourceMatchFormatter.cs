namespace EditBear.Discovery;

public class SourceMatchFormatter
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public IEnumerable<string> Format(List<SourceMatch> hits, bool showEachCall)
    {
        SourceMatch? previous = null;

        foreach (var group in ConsecutiveHits(hits, showEachCall))
        {
            var first = group[0];
            var context = first.Method == null ? string.Empty : $" in {first.Method}";
            var lines = group.Count < MinimumGroup
                ? FormatIndividualHits(group, previous, context)
                : FormatGroup(group, previous, context);

            foreach (var line in lines)
            {
                yield return line;
            }

            previous = group[^1];
        }
    }

    private IEnumerable<List<SourceMatch>> ConsecutiveHits(List<SourceMatch> hits, bool showEachCall)
    {
        var start = 0;

        while (start < hits.Count)
        {
            var first = hits[start];
            var end = start + 1;
            var limit = showEachCall ? 1 : MaximumGroup;

            while (end < hits.Count && end - start < limit && SameGroup(first, hits[end]))
            {
                end++;
            }

            yield return hits[start..end];

            start = end;
        }
    }

    private bool SameGroup(SourceMatch first, SourceMatch next)
    {
        return next.Kind == first.Kind && next.Method == first.Method;
    }

    private IEnumerable<string> FormatIndividualHits(List<SourceMatch> hits, SourceMatch? previous, string context)
    {
        foreach (var hit in hits)
        {
            var same = previous?.Path == hit.Path;
            var prefix = same ? $"  {hit.Kind} " : $"{hit.Kind} {hit.Path}:";
            var repeated = same && previous?.Method == hit.Method && previous?.Snippet == hit.Snippet;
            var snippet = repeated || hit.Snippet == null ? string.Empty : $"  {hit.Snippet}";

            yield return $"{prefix}{hit.Line}{context}{snippet}";

            previous = hit;
        }
    }

    private IEnumerable<string> FormatGroup(List<SourceMatch> group, SourceMatch? previous, string context)
    {
        var first = group[0];

        if (first.Path == group[^1].Path)
        {
            var prefix = previous?.Path == first.Path ? $"  {first.Kind} " : $"{first.Kind} {first.Path}:";
            var numbers = group.Select(hit => hit.Line);

            yield return $"{prefix}{string.Join(',', numbers)}{context}";

            yield break;
        }

        yield return $"{first.Kind}{context}";

        foreach (var file in group.GroupBy(hit => hit.Path))
        {
            var numbers = file.Select(hit => hit.Line);

            yield return $" {file.Key}:{string.Join(',', numbers)}";
        }
    }
}
