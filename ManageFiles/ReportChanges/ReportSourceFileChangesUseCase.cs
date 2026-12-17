using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ManageFiles;

internal class ReportSourceFileChangesUseCase
{
    public int Execute(SourceFileArguments request, FileEditResult? result, WriteSummary? summary)
    {
        if (result == null)
        {
            Console.Error.WriteLine(request.Error);
            return 1;
        }

        if (request.IsMove)
        {
            return ReportMove(result, request.Preview, summary);
        }

        return ReportDeletion(result, request.Preview, summary);
    }

    private static int ReportMove(FileEditResult result, bool preview, WriteSummary? summary)
    {
        var report = summary?.Format(result, "moved 1 file");
        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report,
            "Verified destination bytes and source removal.");
    }

    private static int ReportDeletion(FileEditResult result, bool preview, WriteSummary? summary)
    {
        var count = WriteSummary.Count(result.ChangedFilePaths.Count, "file");
        var report = summary?.Format(result, $"deleted {count}");
        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report,
            $"Verified removal of {count}.", deletion: true);
    }
}
