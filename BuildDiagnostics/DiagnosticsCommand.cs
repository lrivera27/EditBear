namespace EditBear.BuildDiagnostics;

internal class DiagnosticsCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1 || !Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Pipe plain dotnet build output to diagnostics.");
            return 1;
        }

        return new SummarizeBuildUseCase().Execute(Console.In, Console.Out);
    }
}
