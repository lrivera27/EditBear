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
        if (arguments is [_, "--test"] && Console.IsInputRedirected)
        {
            return summarizeTests.Execute(Console.In, Console.Out, null);
        }

        if (arguments is [_, "--test", var status] && Console.IsInputRedirected
            && TestRuns.ExitCode(status) is int exitCode)
        {
            return summarizeTests.Execute(Console.In, Console.Out, exitCode);
        }

        if (arguments is [_, "--test", ..])
        {
            Console.Error.WriteLine("Pipe dotnet test output to diagnostics --test EXIT_CODE. Pass the actual test process exit code.");
            return 1;
        }

        if (arguments is not ([_] or [_, "--context"]) || !Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Pipe plain dotnet build output to diagnostics.");
            return 1;
        }

        return summarizeBuild.Execute(Console.In, Console.Out, arguments.Count == 2);
    }
}
