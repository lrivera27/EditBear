using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ExtractTypes;

internal class ExtractTypesCommand(ExtractTypesOrchestrator orchestrator)
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count < 4 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: extract-types Source.cs Type [Type ...] [Source.cs Type ...] --preview|--apply");
            Console.Error.WriteLine("   or: extract-types --all Source.cs [Source.cs ...] --preview|--apply");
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

    private static List<FileExtractionRequest>? Parse(IReadOnlyList<string> arguments)
    {
        var requests = new List<FileExtractionRequest>();
        var extractAll = arguments[1] == "--all";
        var firstSource = extractAll ? 2 : 1;
        for (var index = firstSource; index < arguments.Count - 1; index++)
        {
            var argument = arguments[index];
            if (argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                var request = new FileExtractionRequest
                {
                    SourcePath = argument,
                    DiscoverNames = extractAll,
                    DeclarationKind = "type",
                };
                requests.Add(request);
                continue;
            }

            if (extractAll)
            {
                Console.Error.WriteLine("Supply only .cs source files after --all.");
                return null;
            }

            if (requests.Count == 0)
            {
                Console.Error.WriteLine("Supply a .cs source file before the type names.");
                return null;
            }

            requests[^1].Names.Add(argument);
        }

        return requests;
    }

    private static int Report(FileEditResult result, bool preview, WriteSummary? summary)
    {
        string? report = null;
        if (summary != null)
        {
            var types = WriteSummary.Count(result.FilePaths.Count, "type");
            report = summary.Format(result, $"extracted {types}");
        }

        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report);
    }

    public static ExtractTypesCommand Create()
    {
        var planSourceEdit = new SourceEditPlanner();
        var planExtraction = new PlanFileExtractionUseCase(planSourceEdit);
        var extractor = new CSharpTypeExtractor();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new ExtractTypesOrchestrator(planExtraction, extractor, applyEdits);
        return new ExtractTypesCommand(orchestrator);
    }
}
