namespace EditBear.BuildDiagnostics;

internal class SummarizeBuildUseCase
{
    public int Execute(TextReader input, TextWriter output, bool includeContext, ValidationStatus? status)
    {
        var messages = new BuildMessages(includeContext, compact: status != null);
        var succeeded = false;
        var failed = false;
        var zeroErrors = false;
        while (input.ReadLine() is { } line)
        {
            if (status?.Collect(line) == true)
            {
                continue;
            }

            var trimmed = line.Trim();
            var text = status == null ? trimmed : BuildDiagnostic.WithoutProjectPrefix(trimmed);
            succeeded |= text == "Build succeeded.";
            failed |= text == "Build FAILED.";
            if (status != null && BuildDiagnostic.ErrorTotal(text) is int total)
            {
                zeroErrors |= total == 0;
                failed |= total != 0;
            }

            messages.Collect(text, output);
        }

        if (status != null && status.ExitCode == null)
        {
            output.WriteLine("Missing or invalid build exit code. Use diagnostics --build EXIT_CODE.");
            return 1;
        }

        messages.Print(output);
        var failureStatus = status?.FailureStatus ?? 1;
        if (failed || messages.HasErrors)
        {
            output.WriteLine("Build FAILED.");
            return failureStatus;
        }

        if (status?.ExitCode is int code && code != 0)
        {
            output.WriteLine($"Build command failed (exit {code}). Check the original log.");
            return failureStatus;
        }

        // Legacy log inspection accepts a success line. The helper also needs the final error total
        if (!succeeded || status != null && !zeroErrors)
        {
            output.WriteLine("Unknown build result. Check the original output and exit code.");
            return 1;
        }

        output.WriteLine("Build succeeded.");
        return 0;
    }
}
