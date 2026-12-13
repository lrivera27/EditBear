using EditBear.Reporting;

namespace EditBear.ExtractEnums;

internal class ExtractEnumsCommand
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count < 3)
        {
            Console.Error.WriteLine("Run dotnet run -- extract-enums Source.cs FirstEnum [NextEnum ...].");
            return 1;
        }

        var enumNames = arguments.Skip(2).ToList();
        var request = new ExtractEnumsRequest
        {
            SourcePath = arguments[1],
            EnumNames = enumNames,
        };
        var useCase = new ExtractEnumsUseCase();
        var result = useCase.Execute(request);
        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        foreach (var file in result.FilePaths)
        {
            Console.WriteLine(file);
        }

        string? report = null;
        if (summary != null)
        {
            var enums = WriteSummary.Count(result.FilePaths.Count, "enum");
            report = summary.Format(result, $"extracted {enums}");
        }

        report ??= FileEditReport.VerificationSummary(result.ChangedFilePaths.Count);
        Console.WriteLine(report);
        return 0;
    }
}
