using EditBear.Reporting;

namespace EditBear.ExtractEnums;

internal class ExtractEnumsCommand(ExtractEnumsUseCase extractEnums)
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        var explicitMode = arguments[^1] is "--preview" or "--apply";
        var end = explicitMode ? arguments.Count - 1 : arguments.Count;
        var requests = new List<ExtractEnumsRequest>();
        for (var index = 1; index < end; index++)
        {
            var argument = arguments[index];
            if (argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                var request = new ExtractEnumsRequest { SourcePath = argument };
                requests.Add(request);
                continue;
            }

            if (requests.Count == 0 || argument.StartsWith("--", StringComparison.Ordinal))
            {
                return Usage();
            }

            requests[^1].EnumNames.Add(argument);
        }

        if (requests.Count == 0 || !explicitMode && requests.Count > 1)
        {
            return Usage();
        }

        var preview = arguments[^1] == "--preview";
        var result = extractEnums.Execute(requests, preview);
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
