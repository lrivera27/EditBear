namespace EditBear.Editing;

public class EditSummary
{
    public string Describe(EditingRequest request)
    {
        var actions = request.Counts.Select(c => Action(c.Key, c.Value));
        var result = string.Join(" and ", actions);
        var operations = request.Groups.SelectMany(g => g.Operations).ToList();
        var methods = operations.Select(o => o.Selector).Distinct().ToList();
        if (methods.Count == 1 && methods[0] != null && operations.All(o => o.Option == "--replace" && !o.Pattern))
        {
            result += $" in {methods[0]}";
        }

        return result;
    }

    private string Action(string noun, int count)
    {
        if (noun.StartsWith("extracted "))
        {
            return noun;
        }

        var verb = noun switch
        {
            "local" => "renamed",
            "method body" => "updated",
            "section" => "replaced",
            "property" or "method" or "dependency" => "added",
            _ => "made"
        };
        var word = count == 1 ? noun : noun.EndsWith('y') ? noun[..^1] + "ies" : noun + "s";
        return $"{verb} {count} {word}";
    }
}
