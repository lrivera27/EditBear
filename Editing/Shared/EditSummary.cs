namespace EditBear.Editing;

public class EditSummary
{
    public string Describe(EditingRequest request, EditingPlan plan)
    {
        var actions = plan.Groups
            .SelectMany(group => group.Steps)
            .GroupBy(step => Noun(step.Operation))
            .Select(group =>
            {
                var count = group.Sum(step => step.Count);

                return Action(group.Key, count);
            });
        var result = string.Join(" and ", actions);
        var operations = request.Groups
            .SelectMany(g => g.Operations)
            .ToList();
        var methods = operations
            .Select(o => o.Selector)
            .Distinct()
            .ToList();

        if (methods.Count == 1 && methods[0] != null && operations.All(o => o.Option == "--replace" && !o.Pattern))
            result += $" in {methods[0]}";

        return result;
    }

    private string Noun(EditOperation operation)
    {
        return operation.Option switch
        {
            "--replace-comment" => "comment replacement",
            "--before" or "--after" => "insertion",
            "--between" => "section",
            "--body" => "method body",
            "--rename" => "local",
            "--properties" or "--property" => "property",
            "--add-method" => "method",
            "--inject" or "--add-dependency" => "dependency",
            "--extract-lines" or "--extract" => $"extracted {operation.Values[^1]} from {operation.Selector}",
            "--replace" or "--replace-total" => "replacement",
            _ => "change"
        };
    }

    private string Action(string noun, int count)
    {
        if (noun.StartsWith("extracted "))
            return noun;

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

    public List<string> Messages(EditingRequest request, EditingPlan plan)
    {
        return plan.Groups
            .SelectMany(group => GroupMessages(group, request.Details))
            .ToList();
    }

    private IEnumerable<string> GroupMessages(EditGroupResult group, bool details)
    {
        foreach (var step in group.Steps)
        {
            if (step.Operation.Pattern)
                yield return MethodMatches(step, details);

            if (details && step.Operation.Option == "--replace-total")
                yield return $"{step.Path} Change {step.Number} matched {step.Count}";
        }

        foreach (var total in group.ReplacementTotals)
        {
            yield return $"Change {total.Key} --replace-total={total.Value}";
        }
    }

    private string MethodMatches(EditStep step, bool details)
    {
        var positions = step.Methods.Select(method => $"{method.Name}:{method.Line}");
        var detail = details ? " " + string.Join(" ", positions) : "";
        var count = step.Methods.Count;
        var plural = count == 1 ? "" : "s";

        return $"{step.Path} matched {count} method{plural} for '{step.Operation.Selector}'.{detail}";
    }
}
