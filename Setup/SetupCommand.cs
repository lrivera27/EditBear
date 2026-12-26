using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Setup;

public class SetupCommand(
    SetupOrchestrator setupOrchestrator,
    ChangeReport report,
    TextWriter output,
    TextWriter error,
    bool summary)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            // Resolve the project skill and install it only when requested
            var result = setupOrchestrator.Orchestrate(arguments);

            if (result is Result<InstallSkillResult>.Failure failure)
                return ReportFailure(failure, timer.Elapsed);

            if (result is Result<InstallSkillResult>.Success success)
                Report(success.Value, timer.Elapsed);

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int ReportFailure(Result<InstallSkillResult>.Failure failure, TimeSpan elapsed)
    {
        if (failure.PartialResult != null)
            Report(failure.PartialResult, elapsed);

        error.WriteLine(failure.Error);

        return 1;
    }

    private void Report(InstallSkillResult result, TimeSpan elapsed)
    {
        var message = result.Status switch
        {
            SkillInstallationStatus.Configured => $"EditBear already configured at {result.Path}",
            SkillInstallationStatus.Preview => $"Would create {result.Path}",
            SkillInstallationStatus.Unverified => $"Unverified {result.Path}",
            SkillInstallationStatus.Installed => $"Verified 1 written file at {result.Path}",
            _ => throw new UnreachableException()
        };
        output.WriteLine(message);

        if (!summary || result.Status != SkillInstallationStatus.Installed)
            return;

        var line = report.Summary("installed the project skill", 1, elapsed);
        output.WriteLine(line);
    }
}
