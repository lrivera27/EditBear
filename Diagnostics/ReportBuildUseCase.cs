using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class ReportBuildUseCase
{
    private readonly CompilerContext _context = new();

    public DiagnosticResult Execute(DiagnosticLog log, string mode, int status)
    {
        var report = new List<string>();
        if (mode == "--context")
        {
            _context.Append(log.Errors, report);
        }
        else if (mode == "--build")
        {
            log.AppendFirst(log.Warnings, report);
            log.AppendFirst(log.Errors, report);
        }
        else
        {
            report.AddRange(log.Warnings);
            report.AddRange(log.Errors);
        }

        var failed = log.Errors.Count > 0 || log.Lines.Contains("Build FAILED.")
            || log.Lines.Any(line => Regex.IsMatch(line, @"^[1-9]\d* Error\(s\)$"));
        var success = log.Lines.Contains("Build succeeded.") && !failed
            && (mode != "--build" || log.Lines.Contains("0 Error(s)"));
        var summary = success ? "Build succeeded." : failed ? "Build FAILED." : "Incomplete or unknown build result.";
        report.Add(status != 0 && !failed ? $"Build exit {status}." : summary);
        return new DiagnosticResult
        {
            Text = string.Join(Environment.NewLine, report),
            Exit = success && status == 0 ? 0 : 1
        };
    }
}
