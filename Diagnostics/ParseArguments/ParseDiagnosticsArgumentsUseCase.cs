namespace EditBear.Diagnostics;

public class ParseDiagnosticsArgumentsUseCase : IUseCase<List<string>, DiagnosticsRequest>
{
    private const string Usage = "Use diagnostics [--context] or diagnostics --test|--build [exit code].";

    public Result<DiagnosticsRequest> Execute(List<string> arguments)
    {
        // Select the report before consuming any input
        if (arguments is ["diagnostics"])
            return new Result<DiagnosticsRequest>.Success(new DiagnosticsRequest());

        if (arguments is ["diagnostics", "--context"])
            return new Result<DiagnosticsRequest>.Success(new DiagnosticsRequest { Mode = DiagnosticMode.Context });

        if (arguments is not ["diagnostics", "--build" or "--test", ..])
            return new Result<DiagnosticsRequest>.Failure(Usage);

        // A missing process code must come from the last log line
        var option = arguments[1];
        var mode = option == "--build" ? DiagnosticMode.Build : DiagnosticMode.Test;

        if (arguments.Count == 2)
            return new Result<DiagnosticsRequest>.Success(new DiagnosticsRequest { Mode = mode });

        if (arguments.Count != 3 || !int.TryParse(arguments[2], out var code))
            return new Result<DiagnosticsRequest>.Failure($"{option} requires an integer exit code.");

        var request = new DiagnosticsRequest { Mode = mode, ExitCode = code };

        return new Result<DiagnosticsRequest>.Success(request);
    }
}
