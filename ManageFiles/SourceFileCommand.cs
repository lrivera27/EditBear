using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ManageFiles;

internal class SourceFileCommand(PlanFileRemovalUseCase planRemoval, ApplyFileEditsUseCase applyEdits)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        var move = arguments[0] == "move-file";
        if (arguments.Count < 3 || move && arguments.Count != 4 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine(move
                ? "Usage: move-file Source.cs Destination.cs --preview|--apply"
                : "Usage: delete-files Source.cs [Source.vb ...] --preview|--apply");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var paths = arguments[1..^1];
        if (paths.Any(path => path.StartsWith("--", StringComparison.Ordinal) || path.Contains('*') || path.Contains('?')))
        {
            Console.Error.WriteLine("Supply explicit source file paths without options or wildcards.");
            return 1;
        }

        if (move)
        {
            var plan = planRemoval.Execute(paths[0], paths[1]);
            var moved = applyEdits.Execute([plan], preview);
            var report = summary?.Format(moved, "moved 1 file");
            return FileEditReport.Print(moved, Environment.CurrentDirectory, preview, report,
                "Verified destination bytes and source removal.");
        }

        var plans = SourceEditBatch.Plan(paths, path => planRemoval.Execute(path));
        var deleted = applyEdits.Execute(plans, preview);
        var count = WriteSummary.Count(deleted.ChangedFilePaths.Count, "file");
        var deletionReport = summary?.Format(deleted, $"deleted {count}");
        return FileEditReport.Print(deleted, Environment.CurrentDirectory, preview, deletionReport,
            $"Verified removal of {count}.", deletion: true);
    }

    public static SourceFileCommand Create()
    {
        var planRemoval = new PlanFileRemovalUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();
        return new SourceFileCommand(planRemoval, applyEdits);
    }
}
