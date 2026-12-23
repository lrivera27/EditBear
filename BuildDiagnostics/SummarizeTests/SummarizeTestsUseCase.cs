namespace EditBear.BuildDiagnostics;

internal class SummarizeTestsUseCase
{
    public int Execute(TextReader input, TextWriter output, ValidationStatus status)
    {
        var runs = new TestRuns();
        var details = new TestDetails();
        Read(input, runs, details, status);
        if (status.ExitCode is not int exitCode)
        {
            output.WriteLine("Missing or invalid test exit code. Use the test helper or diagnostics --test EXIT_CODE.");
            return 1;
        }

        var failureStatus = status.FailureStatus;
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

    private static void Read(TextReader input, TestRuns runs, TestDetails details, ValidationStatus status)
    {
        while (input.ReadLine() is { } line)
        {
            if (status.Collect(line))
            {
                continue;
            }

            var text = line.Trim();
            if (text.Length > 0 && !runs.Collect(text))
            {
                details.Collect(text);
            }
        }
    }
}
