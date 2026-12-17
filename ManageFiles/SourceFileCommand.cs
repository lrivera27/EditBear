using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ManageFiles;

internal class SourceFileCommand(SourceFileOrchestrator orchestrator)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        var move = arguments.Count > 0 && arguments[0] == "move-file";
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

        var sources = move ? paths[..1] : paths;
        var destination = move ? paths[1] : null;
        var result = orchestrator.Orchestrate(sources, destination, preview);
        return Report(result, move, preview, summary);
    }

    private static int Report(FileEditResult result, bool move, bool preview, WriteSummary? summary)
    {
        if (move)
        {
            var report = summary?.Format(result, "moved 1 file");
            return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report,
                "Verified destination bytes and source removal.");
        }

        var count = WriteSummary.Count(result.ChangedFilePaths.Count, "file");
        var deletionReport = summary?.Format(result, $"deleted {count}");
        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, deletionReport,
            $"Verified removal of {count}.", deletion: true);
    }

    public static SourceFileCommand Create()
    {
        var planRemoval = new PlanFileRemovalUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new SourceFileOrchestrator(planRemoval, applyEdits);
        return new SourceFileCommand(orchestrator);
    }
}
