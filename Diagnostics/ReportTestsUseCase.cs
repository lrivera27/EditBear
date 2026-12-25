using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class ReportTestsUseCase
{
    public DiagnosticResult Execute(DiagnosticLog log, int status)
    {
        var report = new List<string>();
        log.AppendFirst(log.Warnings, report);
        log.AppendFirst(log.Errors, report);
        var runs = new TestRunTotals();
        var failure = new TestFailure();
        foreach (var line in log.Lines)
        {
            runs.Observe(line);
            failure.Observe(line);
        }

        var problem = failure.Problem;
        var passed = false;
        report.AddRange(failure.Details.Select(log.Relative));
        if (runs.Complete && runs.Failed > 0)
        {
            report.Add(runs.Summary);
        }
        else if (problem != null)
        {
            report.Add(problem);
        }
        else if (status != 0)
        {
            report.Add($"Test exit {status}.");
        }
        else if (!runs.Complete || failure.Details.Count != 0 || log.Errors.Count != 0)
        {
            report.Add("Incomplete or unknown test result.");
        }
        else if (runs.Passed == 0)
        {
            report.Add($"No tests ran. {runs.Skipped} skipped.");
        }
        else
        {
            report.Add(runs.Summary);
            passed = true;
        }

        return new DiagnosticResult { Text = string.Join(Environment.NewLine, report), Exit = passed ? 0 : 1 };
    }
}
