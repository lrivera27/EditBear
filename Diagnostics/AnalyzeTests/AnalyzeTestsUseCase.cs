using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class AnalyzeTestsUseCase : IUseCase<DiagnosticLog, TestRunResult>
{
    private const string Start = @"^Test run for (.+\.dll) \(.+\)$";
    private const string Summary = @"^(Passed|Failed|Skipped)!\s*-\s*Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*(\d+),\s*Total:\s*(\d+), Duration: .+? - (.+\.dll) \(.+\)$";
    private const string Frame = @"^at .+?\) in (.+:line \d+)$";
    private const int DetailLimit = 4;

    public Result<TestRunResult> Execute(DiagnosticLog log)
    {
        // Trust totals only when every test run has a matching, consistent summary
        var counts = CountCompletedTests(log.Lines);

        // Keep the first failure even for incomplete runs
        var details = ReadFirstFailure(log.Lines);

        // Reconcile the counts, log and process status
        var outcome = DetermineOutcome(log, counts, details.Count);
        var result = new TestRunResult { Counts = counts, Outcome = outcome, Details = details };

        return new Result<TestRunResult>.Success(result);
    }

    private TestCounts? CountCompletedTests(List<string> lines)
    {
        var pending = new List<string>();
        var totals = new TestCounts();

        foreach (var line in lines)
        {
            if (line.StartsWith("Test run for "))
            {
                var assembly = Regex.Match(line, Start).Groups[1].Value.Replace('\\', '/');
                var name = Path.GetFileName(assembly);
                pending.Add(name);

                continue;
            }

            var summary = line.StartsWith("Passed!") || line.StartsWith("Failed!") || line.StartsWith("Skipped!");

            if (!summary)
                continue;

            var match = Regex.Match(line, Summary);

            if (!match.Success || !pending.Remove(match.Groups[6].Value))
                return null;

            var counts = ParseCounts(match.Groups);

            if (counts == null)
                return null;

            totals.Failed += counts.Failed;
            totals.Passed += counts.Passed;
            totals.Skipped += counts.Skipped;
        }

        if (pending.Count != 0 || totals.Passed + totals.Failed + totals.Skipped == 0)
            return null;

        return totals;
    }

    private TestCounts? ParseCounts(GroupCollection groups)
    {
        if (!int.TryParse(groups[2].Value, out var failed)
            || !int.TryParse(groups[3].Value, out var passed)
            || !int.TryParse(groups[4].Value, out var skipped)
            || !int.TryParse(groups[5].Value, out var total))
            return null;

        if (total == 0 || (long)failed + passed + skipped != total)
            return null;

        var expected = failed > 0 ? "Failed" : passed > 0 ? "Passed" : "Skipped";

        if (groups[1].Value != expected)
            return null;

        return new TestCounts { Failed = failed, Passed = passed, Skipped = skipped };
    }

    private List<TestFailureDetail> ReadFirstFailure(List<string> lines)
    {
        var details = new List<TestFailureDetail>();
        var firstFailure = false;
        var message = false;
        var stack = false;

        foreach (var line in lines)
        {
            var startsFailure = line.StartsWith("Failed ");

            if (startsFailure && firstFailure)
                break;

            if (startsFailure)
                firstFailure = true;

            if (!firstFailure || line.Length == 0)
                continue;

            if (IdentifyProblem(line) != null)
                continue;

            if (line is "Error Message:" or "Standard Output Messages:" or "Stack Trace:" || line.StartsWith("Failed!"))
            {
                message = line == "Error Message:";
                stack = line == "Stack Trace:";

                continue;
            }

            var frame = stack ? Regex.Match(line, Frame) : null;

            if (frame is { Success: true })
            {
                details.Add(new TestFailureDetail { Text = frame.Groups[1].Value, IsStackFrame = true });
                stack = false;

                continue;
            }

            if (stack)
                continue;

            var captureMessage = message && details.Count < DetailLimit;

            if (details.Count == 0 || captureMessage)
                details.Add(new TestFailureDetail { Text = line });
        }

        return details;
    }

    private TestOutcome? IdentifyProblem(string line)
    {
        if (line.StartsWith("No test matches") || line.StartsWith("No test is available"))
            return TestOutcome.NoMatches;

        return line switch
        {
            "Test Run Aborted." => TestOutcome.Aborted,
            "Test Run Failed." => TestOutcome.RunFailed,
            "Build FAILED." => TestOutcome.BuildFailed,
            _ => null
        };
    }

    private TestOutcome DetermineOutcome(DiagnosticLog log, TestCounts? counts, int detailCount)
    {
        if (counts is { Failed: > 0 })
            return TestOutcome.Failed;

        var problem = log.Lines
            .Select(IdentifyProblem)
            .FirstOrDefault(value => value.HasValue);

        if (problem.HasValue)
            return problem.Value;

        if (log.ExitCode != 0)
            return TestOutcome.NonzeroExit;

        if (counts == null)
            return TestOutcome.Incomplete;

        var unresolvedFailure = detailCount != 0 || log.Errors.Count != 0;

        if (unresolvedFailure)
            return TestOutcome.Incomplete;

        return counts.Passed == 0 ? TestOutcome.Skipped : TestOutcome.Passed;
    }
}
