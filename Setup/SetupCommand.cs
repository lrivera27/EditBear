using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.Setup;

internal class SetupCommand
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
        var result = new SetupProjectUseCase().Execute(project, preview);
        return Report(result, project, preview, summary);
    }

    public int Prompt()
    {
        Console.WriteLine("EditBear  |  Offline project setup");
        Console.WriteLine("Keep this build in its approved folder. Setup adds the EditBear skill to the project.");
        Console.Write("Paste a project folder, or press Enter to cancel: ");
        var project = Console.ReadLine()?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(project))
        {
            return 0;
        }

        var setup = new SetupProjectUseCase();
        var preview = setup.Execute(project, preview: true);
        var status = Report(preview, project, preview: true);
        if (preview.Succeeded && preview.ChangedFilePaths.Count > 0 && ConfirmSetup())
        {
            var result = setup.Execute(project, preview: false);
            status = Report(result, project, preview: false);
        }

        Console.Write("Press Enter to close.");
        Console.ReadLine();
        return status;
    }

    private static bool ConfirmSetup()
    {
        Console.Write("Apply setup? [y/N] ");
        var answer = Console.ReadLine()?.Trim();
        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase);
    }

    private static int Report(
        FileEditResult result,
        string project,
        bool preview,
        WriteSummary? summary = null)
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
