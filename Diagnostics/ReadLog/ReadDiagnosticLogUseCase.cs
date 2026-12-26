using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class ReadDiagnosticLogUseCase(TextReader input) : IUseCase<DiagnosticsRequest, DiagnosticLog>
{
    private const string ProjectPrefix = @"^\d+(?::\d+)?>\s*";
    private const string Marker = @"^dotnet (test|build) exit code\b";
    private const string Diagnostic = @"(?:^|:\s*)(?:fatal )?(error|warning)(?:\s+\w*\d+)?\s*:";

    public Result<DiagnosticLog> Execute(DiagnosticsRequest request)
    {
        // Remove parallel build prefixes and collect distinct diagnostics in input order
        var log = new DiagnosticLog { ExitCode = request.ExitCode };
        var markers = new List<string>();

        while (input.ReadLine() is { } value)
        {
            var trimmed = value.Trim();
            var line = Regex.Replace(trimmed, ProjectPrefix, "");
            log.Lines.Add(line);

            if (Regex.IsMatch(line, Marker))
            {
                markers.Add(line);

                continue;
            }

            var diagnostic = Regex.Match(line, Diagnostic, RegexOptions.IgnoreCase);

            if (!diagnostic.Success)
                continue;

            var warning = diagnostic.Groups[1].Value.Equals("warning", StringComparison.OrdinalIgnoreCase);
            var messages = warning ? log.Warnings : log.Errors;

            if (!messages.Contains(line))
                messages.Add(line);
        }

        // Only saved process logs require a unique exit code
        if (request.Mode is DiagnosticMode.All or DiagnosticMode.Context)
            return new Result<DiagnosticLog>.Success(log);

        if (request.ExitCode.HasValue && markers.Count > 0)
            return new Result<DiagnosticLog>.Failure("Duplicate exit code.");

        if (request.ExitCode.HasValue)
            return new Result<DiagnosticLog>.Success(log);

        var process = request.Mode == DiagnosticMode.Test ? "test" : "build";
        var lastLine = log.Lines.LastOrDefault();

        // Match the final marker to the requested process
        log.ExitCode = ReadMarker(process, markers, lastLine);

        if (!log.ExitCode.HasValue)
            return new Result<DiagnosticLog>.Failure($"Missing or invalid --{process} exit code.");

        return new Result<DiagnosticLog>.Success(log);
    }

    private int? ReadMarker(string process, List<string> markers, string? lastLine)
    {
        if (markers is not [var marker] || marker != lastLine)
            return null;

        var prefix = $"dotnet {process} exit code ";

        if (!marker.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        return int.TryParse(marker[prefix.Length..], out var code) ? code : null;
    }
}
