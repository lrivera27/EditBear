using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ExtractEnums;

internal class ExtractEnumsCommand(ExtractEnumsOrchestrator orchestrator)
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count < 2)
        {
            return Usage();
        }

        var explicitMode = arguments[^1] is "--preview" or "--apply";
        var requests = Parse(arguments, explicitMode);
        if (requests == null)
        {
            return Usage();
        }

        var preview = arguments[^1] == "--preview";
        var result = orchestrator.Orchestrate(requests, preview);
        return Report(result, explicitMode, preview, summary);
    }

    public static ExtractEnumsCommand Create()
    {
        var source = new SourceEditPlanner();
        var planExtraction = new PlanFileExtractionUseCase(source);
        var extractor = new CSharpEnumExtractor();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new ExtractEnumsOrchestrator(planExtraction, extractor, applyEdits);
        return new ExtractEnumsCommand(orchestrator);
    }

    private static List<FileExtractionRequest>? Parse(IReadOnlyList<string> arguments, bool explicitMode)
    {
        var end = explicitMode ? arguments.Count - 1 : arguments.Count;
        var requests = new List<FileExtractionRequest>();
        for (var index = 1; index < end; index++)
        {
            var argument = arguments[index];
            if (argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                var request = new FileExtractionRequest
                {
                    SourcePath = argument,
                    DeclarationKind = "enum",
                    DestinationSubdirectory = "Types",
                };
                requests.Add(request);
                continue;
            }

            if (requests.Count == 0 || argument.StartsWith("--", StringComparison.Ordinal))
            {
                return null;
            }

            requests[^1].Names.Add(argument);
        }

        if (requests.Count == 0 || !explicitMode && requests.Count > 1)
        {
            return null;
        }

        return requests;
    }

    private static int Report(FileEditResult result, bool explicitMode, bool preview, WriteSummary? summary)
    {
        string? report = null;
        if (summary != null)
        {
            var enums = WriteSummary.Count(result.FilePaths.Count, "enum");
            report = summary.Format(result, $"extracted {enums}");
        }

        if (explicitMode)
        {
            return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report);
        }

        // Existing callers without a mode expect only the extracted paths and verification
        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        foreach (var file in result.FilePaths)
        {
            Console.WriteLine(file);
        }

        report ??= FileEditReport.VerificationSummary(result.ChangedFilePaths.Count);
        Console.WriteLine(report);
        return 0;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("Usage: extract-enums Source.cs Name [Name ...] [Other.cs Name ...] --preview|--apply");
        return 1;
    }
}
