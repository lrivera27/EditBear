using EditBear.Batch;
using EditBear.Refactor;

namespace EditBear.Rename;

internal static class RenameCommand
{
    public static string Describe(RefactorOutcome outcome, string newName)
    {
        var plan = outcome.Plan;
        var otherUses = outcome.OtherUses;
        var updates = new List<string>();
        if (plan.Declarations > 1)
        {
            updates.Add(WriteSummary.Count(plan.Declarations, "declaration"));
        }

        if (plan.Calls > 0)
        {
            updates.Add(WriteSummary.Count(plan.Calls, "call"));
        }

        if (otherUses > 0)
        {
            updates.Add(WriteSummary.Count(otherUses, plan.Calls > 0 ? "other use" : "use"));
        }

        var detail = updates.Count == 0 ? string.Empty : $" ({string.Join(", ", updates)})";
        return $"renamed {outcome.Name} to {newName}{detail}";
    }
}
