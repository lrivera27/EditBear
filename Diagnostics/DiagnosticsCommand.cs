namespace EditBear.Diagnostics;

public class DiagnosticsCommand(
    TextReader input,
    TextWriter output,
    TextWriter error,
    ReportBuildUseCase reportBuild,
    ReportTestsUseCase reportTests)
{
    public int Run(List<string> args)
    {
        try
        {
            return Dispatch(args);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Dispatch(List<string> args)
    {
        var mode = args.Count > 1 ? args[1] : "";
        var process = mode is "--test" or "--build";
        if (!process && args is not ([_] or [_, "--context"]))
        {
            error.WriteLine("Use diagnostics [--context] or diagnostics --test|--build [exit code].");
            return 1;
        }

        var status = 0;
        if (process && (args.Count > 3 || args.Count == 3 && !int.TryParse(args[2], out status)))
        {
            error.WriteLine($"{mode} requires an integer exit code.");
            return 1;
        }

        var log = new DiagnosticLog();
        while (input.ReadLine() is { } line)
        {
            log.Add(line);
        }

        if (process && args.Count == 2 && !log.ReadStatus(mode))
        {
            error.WriteLine($"Missing or invalid {mode} exit code.");
            return 1;
        }

        if (process && args.Count == 3 && log.Markers.Count != 0)
        {
            error.WriteLine("Duplicate exit code.");
            return 1;
        }

        var code = process && args.Count == 2 ? log.ExitCode : status;
        var result = mode == "--test" ? reportTests.Execute(log, code) : reportBuild.Execute(log, mode, code);
        output.WriteLine(result.Text);
        return code is > 0 and <= 255 ? code : result.Exit;
    }
}
