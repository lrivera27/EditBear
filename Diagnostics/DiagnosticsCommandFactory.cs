namespace EditBear.Diagnostics;

public class DiagnosticsCommandFactory
{
    public DiagnosticsCommand Create(TextReader input, TextWriter output, TextWriter error)
    {
        var parseArguments = new ParseDiagnosticsArgumentsUseCase();
        var readLog = new ReadDiagnosticLogUseCase(input);
        var analyzeBuild = new AnalyzeBuildUseCase();
        var readContext = new ReadCompilerContextUseCase();
        var analyzeTests = new AnalyzeTestsUseCase();

        return new DiagnosticsCommand(parseArguments, readLog, analyzeBuild, readContext, analyzeTests, output, error);
    }
}
