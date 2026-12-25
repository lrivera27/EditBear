using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class TestRunTotals
{
    private const string Start = @"^Test run for (.+\.dll) \(.+\)$";
    private const string Result = @"^(Passed|Failed|Skipped)!\s*-\s*Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*(\d+),\s*Total:\s*(\d+), Duration: .+? - (.+\.dll) \(.+\)$";
    private readonly List<string> _pending = [];
    private bool _invalid;
    public long Passed { get; private set; }
    public long Failed { get; private set; }
    public long Skipped { get; private set; }
    public bool Complete => !_invalid && _pending.Count == 0 && Passed + Failed + Skipped > 0;
    public string Summary
    {
        get
        {
            var failed = Failed == 0 ? "" : $"{Failed} failed, ";
            var skipped = Skipped == 0 ? "" : $", {Skipped} skipped";
            return $"{failed}{Passed} passed{skipped}.";
        }
    }

    public void Observe(string line)
    {
        if (line.StartsWith("Test run for "))
        {
            var assembly = Regex.Match(line, Start).Groups[1].Value.Replace('\\', '/');
            var name = Path.GetFileName(assembly);
            _pending.Add(name);
            return;
        }

        if (line.StartsWith("Passed!") || line.StartsWith("Failed!") || line.StartsWith("Skipped!"))
        {
            var match = Regex.Match(line, Result);
            _invalid |= !AddSummary(match);
        }
    }

    private bool AddSummary(Match match)
    {
        var groups = match.Groups;
        if (!match.Success || !_pending.Remove(groups[6].Value)
            || !int.TryParse(groups[2].Value, out var failed)
            || !int.TryParse(groups[3].Value, out var passed)
            || !int.TryParse(groups[4].Value, out var skipped)
            || !int.TryParse(groups[5].Value, out var total)
            || total == 0 || (long)failed + passed + skipped != total)
        {
            return false;
        }

        var expected = failed > 0 ? "Failed" : passed > 0 ? "Passed" : "Skipped";
        if (groups[1].Value != expected)
        {
            return false;
        }

        Failed += failed;
        Passed += passed;
        Skipped += skipped;
        return true;
    }
}
