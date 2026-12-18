namespace EditBear.EditSource;

internal class ReplacementTotal
{
    public int? Expected { get; set; }
    public int Group { get; set; }
    public int Position { get; set; }
    public long Matches { get; private set; }
    public int Files { get; private set; }
    public string Label => $"Group {Group}. Change {Position}";

    public static string Validate(List<EditSourceRequest> requests)
    {
        foreach (var total in Measure(requests))
        {
            if (total.Expected is { } expected && total.Matches != expected)
            {
                return $"{total.Label} expected {expected} matches across the group but found {total.Matches}. No files written.";
            }

            if (total.Matches == 0)
            {
                return $"{total.Label} found no exact match across the group. No files written.";
            }
        }

        return string.Empty;
    }

    public static List<ReplacementTotal> Measure(List<EditSourceRequest> requests)
    {
        // Combine counts only after every worker has finished its file
        var totals = new Dictionary<ReplacementTotal, ReplacementTotal>();
        foreach (var change in requests.SelectMany(request => request.Changes))
        {
            if (change.Total is not { } rule)
            {
                continue;
            }

            if (!totals.TryGetValue(rule, out var total))
            {
                total = new ReplacementTotal { Expected = rule.Expected, Group = rule.Group, Position = rule.Position };
                totals.Add(rule, total);
            }

            if (change.MatchedCount > 0)
            {
                total.Matches += change.MatchedCount;
                total.Files++;
            }
        }

        return totals.Values.OrderBy(total => total.Group).ThenBy(total => total.Position).ToList();
    }
}
