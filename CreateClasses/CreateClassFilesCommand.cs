using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.CreateClasses;

internal class CreateClassFilesCommand(CreateClassFileOrchestrator orchestrator)
{
    private const string Usage = "Usage: create-classes Directory Namespace Name [Name ...] [--next ...] --preview|--apply";

    public int Run(List<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count < 5 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var requests = Parse(arguments);
        if (requests == null)
        {
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var result = orchestrator.Orchestrate(requests, preview);
        return Report(result, preview, summary);
    }

    private static int Report(FileEditResult result, bool preview, WriteSummary? summary)
    {
        string? report = null;
        if (summary != null)
        {
            var classes = WriteSummary.Count(result.ChangedFilePaths.Count, "class", "classes");
            report = summary.Format(result, $"created {classes}");
        }

        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report);
    }

    public static CreateClassFilesCommand Create()
    {
        var createClasses = new CreateClassesUseCase();
        var planClasses = new PlanClassFilesUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new CreateClassFileOrchestrator(createClasses, planClasses, applyEdits);
        return new CreateClassFilesCommand(orchestrator);
    }

    private static List<CreateClassFilesRequest>? Parse(List<string> arguments)
    {
        var requests = new List<CreateClassFilesRequest>();
        var start = 1;
        for (var end = start; end < arguments.Count; end++)
        {
            if (end < arguments.Count - 1 && arguments[end] != "--next")
            {
                continue;
            }

            if (end - start < 3 || string.IsNullOrWhiteSpace(arguments[start])
                || arguments[start].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine(Usage);
                return null;
            }

            var options = arguments[(start + 2)..end];
            var classes = CreateClassesCommand.Parse(options);
            if (classes == null)
            {
                Console.Error.WriteLine(Usage);
                return null;
            }

            var request = new CreateClassFilesRequest
            {
                DirectoryPath = arguments[start],
                Namespace = arguments[start + 1],
                Classes = classes,
            };
            requests.Add(request);
            start = end + 1;
        }

        return requests;
    }
}
