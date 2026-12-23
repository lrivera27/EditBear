namespace EditBear.BuildDiagnostics;

internal class SummarizeTestsUseCase
{
    public int Execute(TextReader input, TextWriter output, int? suppliedExitCode)
    {
        var runs = new TestRuns();
        var details = new TestDetails();
        var status = Read(input, runs, details, suppliedExitCode);
        if (status is not int exitCode)
        {
            output.WriteLine("Missing or invalid test exit code. Use the test helper or diagnostics --test EXIT_CODE.");
            return 1;
        }

        // Status 256 would become success on a shell that keeps only the low byte
        var failureStatus = exitCode is > 0 and <= byte.MaxValue ? exitCode : 1;
        details.Print(output);
        var error = runs.Error();
        if (error != null)
        {
            output.WriteLine(error);
            return failureStatus;
        }

        // A test host or a later build target can fail even after a passing summary
        if (runs.Failed == 0 && (exitCode != 0 || details.HasError))
        {
            output.WriteLine($"Test command failed or reported errors (exit {exitCode}). Check the original log.");
            return failureStatus;
        }

        var failed = runs.Failed > 0 ? $"{runs.Failed} failed, " : string.Empty;
        var skipped = runs.Skipped > 0 ? $", {runs.Skipped} skipped" : string.Empty;
        output.WriteLine($"{failed}{runs.Passed} passed{skipped}.");
        return runs.Failed > 0 ? failureStatus : 0;
    }

    private static int? Read(TextReader input, TestRuns runs, TestDetails details, int? exitCode)
    {
        // The helpers send the process status last. Drain the pipe even on a malformed or duplicate ending
        const string ending = "dotnet test exit code ";
        var status = (string?)null;
        while (input.ReadLine() is { } line)
        {
            if (status != null)
            {
                status = string.Empty;
                continue;
            }

            if (line.StartsWith(ending, StringComparison.Ordinal))
            {
                status = line[ending.Length..];
                continue;
            }

            var text = line.Trim();
            if (text.Length > 0 && !runs.Collect(text))
            {
                details.Collect(text);
            }
        }

        if (status == null)
        {
            return exitCode;
        }

        return exitCode == null ? TestRuns.ExitCode(status) : null;
    }
}
