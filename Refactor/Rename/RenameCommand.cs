using EditBear.EditSource;
using EditBear.Reporting;

namespace EditBear.Refactor;

internal static class RenameCommand
{
    public static RenameRequest? Parse(List<string> arguments)
    {
        if (arguments is not (["rename", _, _] or ["rename", _, _, "--expect", _]))
        {
            return null;
        }

        var selector = new MethodSelector(arguments[1]);
        var request = new RenameRequest { Selector = selector.Text, NewName = arguments[2] };
        if (!selector.HasPattern)
        {
            return arguments.Count == 3 ? request : null;
        }

        var expected = arguments.Count == 5 ? SourceChange.ParseCount(arguments[4]) : null;
        if (arguments.Count == 5 && expected == null)
        {
            return null;
        }

        request.Pattern = RenamePattern.Parse(selector, request.NewName, expected);
        return request.Pattern != null ? request : null;
    }

    public static string Describe(RefactorOutcome outcome, string newName)
    {
        var plan = outcome.Plan;
        var otherUses = outcome.OtherUses;
        var updates = new List<string>();
        if (plan.Declarations > 1)
        {
            var declarations = WriteSummary.Count(plan.Declarations, "declaration");
            updates.Add(declarations);
        }

        if (plan.Calls > 0)
        {
            var calls = WriteSummary.Count(plan.Calls, "call");
            updates.Add(calls);
        }

        if (otherUses > 0)
        {
            var uses = WriteSummary.Count(otherUses, plan.Calls > 0 ? "other use" : "use");
            updates.Add(uses);
        }

        var detail = updates.Count == 0 ? string.Empty : $" ({string.Join(", ", updates)})";
        if (outcome.Step is RenameRequest { Pattern: not null })
        {
            var count = WriteSummary.Count(outcome.SelectedMembers, "member");
            return $"renamed {count} from {outcome.Name} to {newName}{detail}";
        }

        return $"renamed {outcome.Name} to {newName}{detail}";
    }
}
