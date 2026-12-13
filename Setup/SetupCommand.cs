using EditBear.Batch;

namespace EditBear.Setup;

internal class SetupCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments.Count is < 2 or > 3 || arguments[^1] is not ("--preview" or "--apply")
            || arguments.Count == 3 && arguments[1].StartsWith("--"))
        {
            Console.Error.WriteLine("Usage: dotnet EditBear.dll setup [project-folder] --preview|--apply");
            return 1;
        }

        var project = arguments.Count == 3 ? arguments[1] : ".";
        return Configure(project, arguments[^1] == "--preview", out _);
    }

    private static int Configure(string project, bool preview, out bool pending)
    {
        var result = new SetupProjectUseCase().Execute(project, preview);
        pending = result.Succeeded && result.ChangedFilePaths.Count > 0;
        if (result.Succeeded && !pending)
        {
            Console.WriteLine("EditBear is already configured. No files changed.");
            return 0;
        }

        var status = BatchCommand.Report(result, project, preview);
        if (status == 0 && !preview)
        {
            Console.WriteLine("Ready. Start a new agent session in this project. Use $editbear in clients that support skills.");
        }

        return status;
    }

    public int Prompt()
    {
        Console.WriteLine("EditBear  |  Offline project setup");
        Console.WriteLine("Keep this build in its approved folder. Setup adds project instructions and the EditBear skill.");
        Console.Write("Paste a project folder, or press Enter to cancel: ");
        var project = Console.ReadLine()?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(project))
        {
            return 0;
        }

        var status = Configure(project, true, out var pending);
        if (pending)
        {
            Console.Write("Apply setup? [y/N] ");
            if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
            {
                status = Configure(project, false, out _);
            }
        }

        Console.Write("Press Enter to close.");
        Console.ReadLine();
        return status;
    }
}
