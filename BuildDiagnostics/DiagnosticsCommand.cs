namespace EditBear.BuildDiagnostics;

internal class DiagnosticsCommand(SummarizeBuildUseCase summarizeBuild)
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments is not ([_] or [_, "--context"]) || !Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Pipe plain dotnet build output to diagnostics.");
            return 1;
        }

        return summarizeBuild.Execute(Console.In, Console.Out, arguments.Count == 2);
    }
}
