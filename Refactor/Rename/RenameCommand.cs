using EditBear.Reporting;

namespace EditBear.Refactor;

internal static class RenameCommand
{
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
        return $"renamed {outcome.Name} to {newName}{detail}";
    }
}
