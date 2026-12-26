using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MemberSummary
{
    public string Message(MemberCounts counts)
    {
        var replaced = counts.Replacements > 0 ? $", replaced arguments: {counts.Replacements}" : "";
        var other = counts.Other > 0 ? $", other uses: {counts.Other}" : "";

        return $"Planned declarations: {counts.Declarations}, call sites: {counts.Calls}{other}{replaced}.";
    }

    public string Action(MemberChangeRequest request, MemberCounts counts)
    {
        var options = request.Options;
        var members = request.Selection.Members;
        var selector = Selector(options, members);
        var target = members.Count > 1 ? selector : selector.Split('(')[0];
        var callCount = counts.Calls == 1 ? "1 call" : $"{counts.Calls} calls";
        var summary = $"updated {callCount} to {target}";

        if (options.Rename != null)
        {
            var source = members.Count > 1 ? $"{members.Count} members" : selector;
            var details = Details(counts, callCount);
            summary = $"renamed {source} to {options.Rename} ({details})";
        }

        var action = ParameterAction(options);

        if (action.Length > 0)
        {
            summary = options.Operation == "--add" && options.Rename == null
                ? $"added a parameter to {target} and updated {callCount}"
                : summary + " and " + action;
        }

        if (counts.Replacements > 0 && options.Rename != null)
            summary += $" and replaced {counts.Replacements} arguments";

        if (counts.Replacements > 0 && options.Verb == "change-signature" && options.Rename == null)
            summary += $", {counts.Replacements} literal replacements";

        return summary;
    }

    private string Selector(MemberArguments options, List<ISymbol> members)
    {
        if (members.Count > 1)
            return $"{members.Count} methods matching '{options.Selector.Text}'";

        if (options.Verb == "rename" && members[0] is IMethodSymbol method)
            return method.ToDisplayString();

        return options.Selector.Text;
    }

    private string Details(MemberCounts counts, string callCount)
    {
        var details = counts.Declarations > 1 ? $"{counts.Declarations} declarations, {callCount}" : callCount;

        if (counts.Other > 0)
            details += $", {counts.Other} other use" + (counts.Other > 1 ? "s" : "");

        return details;
    }

    private string ParameterAction(MemberArguments options)
    {
        return options.Operation switch
        {
            "--add" => "added parameter " + options.Value.Split(' ')[1],
            "--remove" => "removed parameter " + options.Value,
            "--rename" => "renamed parameter " + options.Value + " to " + options.Argument,
            "--reorder" => "reordered parameters",
            _ => ""
        };
    }
}
