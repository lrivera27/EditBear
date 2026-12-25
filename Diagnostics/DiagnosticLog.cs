using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class DiagnosticLog
{
    private const string Marker = @"^dotnet (test|build) exit code\b";
    private readonly string _prefix = Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory) + Path.DirectorySeparatorChar;
    public List<string> Lines { get; } = [];
    public List<string> Markers { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
    public int ExitCode { get; private set; }

    public void Add(string value)
    {
        var line = Regex.Replace(value.Trim(), @"^\d+(?::\d+)?>\s*", "");
        Lines.Add(line);
        if (Regex.IsMatch(line, Marker))
        {
            Markers.Add(line);
            return;
        }

        var diagnostic = Regex.Match(line, @"(?:^|:\s*)(?:fatal )?(error|warning)(?:\s+\w*\d+)?\s*:", RegexOptions.IgnoreCase);
        if (!diagnostic.Success)
        {
            return;
        }

        var warning = diagnostic.Groups[1].Value.Equals("warning", StringComparison.OrdinalIgnoreCase);
        var messages = warning ? Warnings : Errors;
        if (!messages.Contains(line))
        {
            messages.Add(line);
        }
    }

    public bool ReadStatus(string mode)
    {
        if (Markers.Count != 1 || Markers[0] != Lines[^1])
        {
            return false;
        }

        var prefix = $"dotnet {mode[2..]} exit code ";
        var marker = Markers[0];
        if (!marker.StartsWith(prefix, StringComparison.Ordinal) || !int.TryParse(marker[prefix.Length..], out var code))
        {
            return false;
        }

        ExitCode = code;
        return true;
    }

    public string Relative(string line)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return line.Replace(_prefix, "", comparison);
    }

    public void AppendFirst(List<string> messages, List<string> report)
    {
        if (messages.Count == 0)
        {
            return;
        }

        var suffix = messages.Count == 1 ? "" : $" (+{messages.Count - 1} more)";
        var first = Relative(messages[0]);
        report.Add(first + suffix);
    }
}
