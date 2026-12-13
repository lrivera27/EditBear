using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.Setup;

internal class SetupCommand(SetupProjectUseCase setup)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count is < 2 or > 3 || arguments[^1] is not ("--preview" or "--apply")
            || arguments.Count == 3 && arguments[1].StartsWith("--"))
        {
            Console.Error.WriteLine("Usage: dotnet EditBear.dll setup [project-folder] --preview|--apply");
            return 1;
        }

        var project = arguments.Count == 3 ? arguments[1] : ".";
        var preview = arguments[^1] == "--preview";
        var result = setup.Execute(project, preview);
        return Report(result, project, preview, summary);
    }

    private static int Report(
        FileEditResult result,
        string project,
        bool preview,
        WriteSummary? summary)
    {
        if (result.Succeeded && result.ChangedFilePaths.Count == 0)
        {
            Console.WriteLine("EditBear is already configured. No files changed.");
            return 0;
        }

        var report = summary?.Format(result, "installed the project skill");
        var status = FileEditReport.Print(result, project, preview, report);
        if (status == 0 && !preview && summary == null)
        {
            Console.WriteLine("Ready. Start a new agent session in this project. Use $editbear in clients that support skills.");
        }

        return status;
    }
}
