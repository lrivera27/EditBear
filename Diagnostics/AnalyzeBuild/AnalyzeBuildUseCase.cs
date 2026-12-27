using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class AnalyzeBuildUseCase : IUseCase<DiagnosticLog, BuildOutcome>
{
    private const string NonzeroErrors = @"^[1-9]\d* Error\(s\)$";

    public Result<BuildOutcome> Execute(DiagnosticLog log)
    {
        // Any evidence of failure overrides a success banner
        if (log.Errors.Count > 0)
            return new Result<BuildOutcome>.Success(BuildOutcome.Failed);

        if (log.Lines.Contains("Build FAILED."))
            return new Result<BuildOutcome>.Success(BuildOutcome.Failed);

        if (log.Lines.Any(line => Regex.IsMatch(line, NonzeroErrors)))
            return new Result<BuildOutcome>.Success(BuildOutcome.Failed);

        // Preserve a failing process status when the log itself shows no errors
        if (log.ExitCode is not (null or 0))
            return new Result<BuildOutcome>.Success(BuildOutcome.NonzeroExit);

        // An exit code alone cannot confirm that the build produced a summary
        if (!log.Lines.Contains("Build succeeded."))
        {
            var missing = log.ExitCode.HasValue ? BuildOutcome.Unknown : BuildOutcome.Incomplete;

            return new Result<BuildOutcome>.Success(missing);
        }

        if (log.ExitCode.HasValue && !log.Lines.Contains("0 Error(s)"))
            return new Result<BuildOutcome>.Success(BuildOutcome.Incomplete);

        return new Result<BuildOutcome>.Success(BuildOutcome.Succeeded);
    }
}
