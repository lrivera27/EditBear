using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal class PlanFileRemovalUseCase
{
    public FileRemovalPlan Execute(List<string> sources, string? destination = null)
    {
        if (sources.Count == 0)
        {
            return new FileRemovalPlan { Error = "Supply at least one source file." };
        }

        if (destination != null && sources.Count != 1)
        {
            return new FileRemovalPlan { Error = "Supply exactly one source file to move." };
        }

        var edits = PlanFiles(sources, destination);
        foreach (var edit in edits)
        {
            if (edit.Error.Length > 0)
            {
                return new FileRemovalPlan { Error = edit.Error };
            }
        }

        return new FileRemovalPlan { Edits = edits };
    }

    private static IReadOnlyList<PlannedSourceEdit> PlanFiles(List<string> sources, string? destination)
    {
        return SourceEditBatch.Plan(sources, source => FileRemovalPlanner.PlanFile(source, destination));
    }
}
