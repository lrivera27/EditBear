namespace EditBear.Refactoring;

public class DescribeMemberChangesUseCase : IUseCase<DescribeMemberChangesRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(DescribeMemberChangesRequest request)
    {
        // Describe the selected scope before the per-interface notices
        var changes = request.Changes;
        var messages = new List<string>();

        if (request.Options.Selector.Wildcard)
            messages.Add($"Matched {changes.MemberCount} members");

        // Preserve the order in which contracts were discovered
        var contracts = changes.Interfaces.Select(type => $"Scope includes {type.Name} callers.");
        messages.AddRange(contracts);

        // Report the totals for the entire selection and the verified action
        var message = Message(changes);
        var action = Action(request.Options, changes);
        messages.Add(message);
        var step = new RefactoringStepResult
        {
            Edits = changes.Edits,
            Checks = changes.Checks,
            Messages = messages,
            Summary = [action]
        };

        return new Result<RefactoringStepResult>.Success(step);
    }

    private string Message(ChangeMembersResult counts)
    {
        var replaced = counts.Replacements > 0 ? $", replaced arguments: {counts.Replacements}" : "";
        var other = counts.Other > 0 ? $", other uses: {counts.Other}" : "";

        return $"Planned declarations: {counts.Declarations}, call sites: {counts.Calls}{other}{replaced}.";
    }

    private string Action(MemberArguments options, ChangeMembersResult counts)
    {
        var selector = Selector(options, counts);
        var target = counts.MemberCount > 1 ? selector : selector.Split('(')[0];
        var callCount = counts.Calls == 1 ? "1 call" : $"{counts.Calls} calls";
        var summary = $"updated {callCount} to {target}";

        if (options.Rename != null)
        {
            var source = counts.MemberCount > 1 ? $"{counts.MemberCount} members" : selector;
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

    private string Selector(MemberArguments options, ChangeMembersResult counts)
    {
        if (counts.MemberCount > 1)
            return $"{counts.MemberCount} methods matching '{options.Selector.Text}'";

        if (counts.RenamedMethod is { } method)
            return method.ToDisplayString();

        return options.Selector.Text;
    }

    private string Details(ChangeMembersResult counts, string callCount)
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
