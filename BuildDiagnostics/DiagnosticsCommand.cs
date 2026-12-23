namespace EditBear.BuildDiagnostics;

internal class DiagnosticsCommand(SummarizeBuildUseCase summarizeBuild, SummarizeTestsUseCase summarizeTests)
{
    public static DiagnosticsCommand Create()
    {
        var build = new SummarizeBuildUseCase();
        var tests = new SummarizeTestsUseCase();
        return new DiagnosticsCommand(build, tests);
    }

    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments is [_, "--test" or "--build", ..])
        {
            return ReportProcess(arguments);
        }

        if (arguments is not ([_] or [_, "--context"]) || !Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Pipe plain dotnet build output to diagnostics.");
            return 1;
        }

        return summarizeBuild.Execute(Console.In, Console.Out, arguments.Count == 2, null);
    }

    private int ReportProcess(IReadOnlyList<string> arguments)
    {
        var command = arguments[1][2..];
        var code = arguments.Count == 3 ? ValidationStatus.Parse(arguments[2]) : null;
        if (!Console.IsInputRedirected || arguments.Count != 2 && code == null)
        {
            Console.Error.WriteLine($"Pipe dotnet {command} output to diagnostics --{command} EXIT_CODE. Pass the actual {command} process exit code.");
            return 1;
        }

        var status = new ValidationStatus(command, code);
        return command == "test"
            ? summarizeTests.Execute(Console.In, Console.Out, status)
            : summarizeBuild.Execute(Console.In, Console.Out, false, status);
    }
}
