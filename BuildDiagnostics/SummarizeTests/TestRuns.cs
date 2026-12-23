using System.Globalization;
using System.Text.RegularExpressions;

namespace EditBear.BuildDiagnostics;

internal class TestRuns
{
    private const string Start = "Test run for ";
    private static readonly Regex Summary = new(
        @"^(?<status>Passed|Failed|Skipped)!\s*-\s*Failed:\s*(?<failed>[0-9]+),\s*Passed:\s*(?<passed>[0-9]+)," +
        @"\s*Skipped:\s*(?<skipped>[0-9]+),\s*Total:\s*(?<total>[0-9]+),\s*Duration: [^-]+ - (?<file>.+\.(?:dll|exe)) \([^)]+\)$",
        RegexOptions.CultureInvariant);

    // Test projects and target frameworks can finish in a different order from their starts
    private readonly Dictionary<string, int> _pending = new(StringComparer.Ordinal);
    private bool _invalid;
    private bool _noMatch;

    public long Passed { get; private set; }
    public long Failed { get; private set; }
    public long Skipped { get; private set; }

    public static int? ExitCode(string? text)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var code) ? code : null;
    }

    public bool Collect(string text)
    {
        if (text.StartsWith(Start, StringComparison.Ordinal))
        {
            Begin(text);
            return true;
        }

        if (text.StartsWith("Passed!", StringComparison.Ordinal) || text.StartsWith("Failed!", StringComparison.Ordinal)
            || text.StartsWith("Skipped!", StringComparison.Ordinal))
        {
            Finish(text);
            return true;
        }

        if (text.StartsWith("No test matches", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("No test is available", StringComparison.OrdinalIgnoreCase))
        {
            _noMatch = true;
            return true;
        }

        return false;
    }

    public string? Error()
    {
        if (_noMatch)
        {
            return "No tests matched for at least one target. Check the filter and project.";
        }

        if (_invalid || _pending.Count > 0 || Passed + Failed + Skipped == 0)
        {
            return "Incomplete or unknown test results. Check the original log.";
        }

        if (Passed + Failed == 0)
        {
            return $"No tests ran. {Skipped} skipped.";
        }

        return null;
    }

    private void Begin(string text)
    {
        var end = text.LastIndexOf(" (", StringComparison.Ordinal);
        if (end <= Start.Length || !text.EndsWith(')'))
        {
            _invalid = true;
            return;
        }

        var path = text[Start.Length..end];
        var file = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        _pending[file] = _pending.GetValueOrDefault(file) + 1;
    }

    private void Finish(string text)
    {
        var summary = Summary.Match(text);
        if (!summary.Success)
        {
            _invalid = true;
            return;
        }

        var fields = summary.Groups;
        var file = fields["file"].Value;
        if (!_pending.TryGetValue(file, out var active)
            || Count(fields["failed"]) is not int failed || Count(fields["passed"]) is not int passed
            || Count(fields["skipped"]) is not int skipped || Count(fields["total"]) is not int total
            || total == 0 || (long)failed + passed + skipped != total)
        {
            _invalid = true;
            return;
        }

        var status = fields["status"].Value;
        if ((status == "Failed") != (failed > 0) || status == "Skipped" && passed > 0)
        {
            _invalid = true;
            return;
        }

        if (active == 1)
        {
            _pending.Remove(file);
        }
        else
        {
            _pending[file] = active - 1;
        }

        Passed += passed;
        Failed += failed;
        Skipped += skipped;
    }

    private static int? Count(Group field)
    {
        return int.TryParse(field.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;
    }
}
