using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.ExtractTypes;

internal class ExtractTypesCommand
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count < 4 || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: extract-types Source.cs Type [Type ...] [Source.cs Type ...] --preview|--apply");
            Console.Error.WriteLine("   or: extract-types --all Source.cs [Source.cs ...] --preview|--apply");
            return 1;
        }

        var requests = new List<ExtractTypesRequest>();
        var extractAll = arguments[1] == "--all";
        var firstSource = extractAll ? 2 : 1;
        for (var index = firstSource; index < arguments.Count - 1; index++)
        {
            var argument = arguments[index];
            if (argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                var request = new ExtractTypesRequest { SourcePath = argument, ExtractAll = extractAll };
                requests.Add(request);
                continue;
            }

            if (extractAll)
            {
                Console.Error.WriteLine("Supply only .cs source files after --all.");
                return 1;
            }

            if (requests.Count == 0)
            {
                Console.Error.WriteLine("Supply a .cs source file before the type names.");
                return 1;
            }

            requests[^1].TypeNames.Add(argument);
        }

        var preview = arguments[^1] == "--preview";
        var planner = new PlanTypeExtractionUseCase();
        var result = new ApplyFileEditsUseCase().Execute(requests, preview, planner.Execute);
        string? report = null;
        if (summary != null)
        {
            var types = WriteSummary.Count(result.FilePaths.Count, "type");
            report = summary.Format(result, $"extracted {types}");
        }

        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report);
    }
}
