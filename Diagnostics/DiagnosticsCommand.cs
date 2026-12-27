using System.Diagnostics;

namespace EditBear.Diagnostics;

public class DiagnosticsCommand(
    ParseDiagnosticsArgumentsUseCase parseArguments,
    ReadDiagnosticLogUseCase readLog,
    AnalyzeBuildUseCase analyzeBuild,
    ReadCompilerContextUseCase readContext,
    AnalyzeTestsUseCase analyzeTests,
    TextWriter output,
    TextWriter error)
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int MaximumExitCode = 255;
    private const int DiagnosticLimit = 240;
    private const int LineLimit = 160;
    private const int TestMessageLimit = 200;

    public int Run(List<string> arguments)
    {
        try
        {
            // Validate the mode and any explicit exit code before reading stdin
            var parsed = parseArguments.Execute(arguments);

            if (parsed is not Result<DiagnosticsRequest>.Success { Value: var request })
                return ReportFailure(parsed);

            // Collect diagnostics and validate the process exit marker
            var input = readLog.Execute(request);

            if (input is not Result<DiagnosticLog>.Success { Value: var log })
                return ReportFailure(input);

            if (request.Mode == DiagnosticMode.Test)
                return Tests(log);

            return Build(log, request.Mode);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Build(DiagnosticLog log, DiagnosticMode mode)
    {
        // Reconcile the build evidence with the process exit code
        var build = analyzeBuild.Execute(log);

        if (build is not Result<BuildOutcome>.Success { Value: var outcome })
            return ReportFailure(build);

        if (mode == DiagnosticMode.Context)
        {
            // Resolve only the first located compiler error
            var context = readContext.Execute(log.Errors);
            WriteContext(context, log.Errors);
        }
        else if (mode == DiagnosticMode.Build)
            WriteFirstDiagnostics(log);
        else
        {
            WriteAllDiagnostics(log);
        }

        var summary = outcome switch
        {
            BuildOutcome.Failed => "Build FAILED.",
            BuildOutcome.NonzeroExit => $"Build exit {log.ExitCode}.",
            BuildOutcome.Succeeded => "Build succeeded.",
            BuildOutcome.Unknown => "Unknown build result. Check the original output and exit code.",
            _ => "Incomplete or unknown build result."
        };
        output.WriteLine(summary);

        return ExitCode(log.ExitCode, outcome is BuildOutcome.Succeeded);
    }

    private void WriteContext(Result<CompilerContext> result, List<string> errors)
    {
        if (result is Result<CompilerContext>.Failure { PartialResult: { } partial } failure)
        {
            WriteDiagnostic(partial.Diagnostic);
            output.WriteLine(failure.Error);

            return;
        }

        if (result is not Result<CompilerContext>.Success { Value: var context })
        {
            foreach (var errorLine in errors.Take(1))
            {
                output.WriteLine(errorLine);
            }

            return;
        }

        WriteDiagnostic(context.Diagnostic);

        if (context.Member != null)
            output.WriteLine(context.Member);

        var index = Math.Max(1, context.Line - 1);

        foreach (var text in context.Lines)
        {
            var lastStart = Math.Max(0, text.Length - LineLimit);
            var start = Math.Clamp(context.Column - 1 - LineLimit / 2, 0, lastStart);
            var end = Math.Min(text.Length, start + LineLimit);
            var marker = index == context.Line ? ">" : " ";
            output.WriteLine($"{marker}{index} | {text[start..end]}");
            index++;
        }
    }

    private void WriteDiagnostic(string diagnostic)
    {
        var excerpt = diagnostic.Length > DiagnosticLimit ? diagnostic[..DiagnosticLimit] + "..." : diagnostic;
        output.WriteLine(excerpt);
    }

    private void WriteAllDiagnostics(DiagnosticLog log)
    {
        foreach (var line in log.Warnings.Concat(log.Errors))
        {
            output.WriteLine(line);
        }
    }

    private void WriteFirstDiagnostics(DiagnosticLog log)
    {
        WriteFirst(log.Warnings);
        WriteFirst(log.Errors);
    }

    private void WriteFirst(List<string> messages)
    {
        if (messages.Count == 0)
            return;

        var suffix = messages.Count == 1 ? "" : $" (+{messages.Count - 1} more)";
        var first = Relative(messages[0]);
        output.WriteLine(first + suffix);
    }

    private string Relative(string line)
    {
        var prefix = Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        return line.Replace(prefix, "", comparison);
    }

    private int Tests(DiagnosticLog log)
    {
        // Check test totals and collect details of the first failure
        var tests = analyzeTests.Execute(log);

        if (tests is not Result<TestRunResult>.Success { Value: var result })
            return ReportFailure(tests);

        WriteFirstDiagnostics(log);

        foreach (var detail in result.Details)
        {
            var clipMessage = !detail.IsStackFrame && detail.Text.Length > TestMessageLimit;
            var excerpt = clipMessage ? detail.Text[..TestMessageLimit] + "..." : detail.Text;
            var line = Relative(excerpt);
            output.WriteLine(line);
        }

        var summary = result.Outcome switch
        {
            TestOutcome.Passed or TestOutcome.Failed when result.Counts != null => TestSummary(result.Counts),
            TestOutcome.Skipped when result.Counts != null => $"No tests ran. {result.Counts.Skipped} skipped.",
            TestOutcome.NoMatches => "No tests matched.",
            TestOutcome.Aborted => "Test Run Aborted.",
            TestOutcome.RunFailed => "Test Run Failed.",
            TestOutcome.BuildFailed => "Build FAILED.",
            TestOutcome.NonzeroExit => $"Test exit {log.ExitCode}.",
            _ => "Incomplete or unknown test result."
        };
        output.WriteLine(summary);

        return ExitCode(log.ExitCode, result.Outcome == TestOutcome.Passed);
    }

    private string TestSummary(TestCounts counts)
    {
        var failed = counts.Failed == 0 ? "" : $"{counts.Failed} failed, ";
        var skipped = counts.Skipped == 0 ? "" : $", {counts.Skipped} skipped";

        return $"{failed}{counts.Passed} passed{skipped}.";
    }

    private int ExitCode(int? status, bool succeeded)
    {
        if (status is > 0 and <= MaximumExitCode)
            return status.Value;

        return succeeded ? Success : Failure;
    }

    private int ReportFailure<T>(Result<T> result) where T : notnull
    {
        if (result is not Result<T>.Failure failure)
            throw new UnreachableException();

        error.WriteLine(failure.Error);

        return Failure;
    }
}
