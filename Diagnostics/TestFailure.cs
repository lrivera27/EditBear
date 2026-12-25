using System.Text.RegularExpressions;

namespace EditBear.Diagnostics;

public class TestFailure
{
    private const int MessageLimit = 200;
    private bool _message;
    private bool _stack;
    private int _failures;
    public List<string> Details { get; } = [];
    public string? Problem { get; private set; }

    public void Observe(string line)
    {
        if (line.StartsWith("No test matches") || line.StartsWith("No test is available"))
        {
            Problem ??= "No tests matched.";
            return;
        }

        if (line is "Test Run Aborted." or "Test Run Failed." or "Build FAILED.")
        {
            Problem ??= line;
            return;
        }

        if (line.StartsWith("Failed "))
        {
            _failures++;
        }

        if (_failures != 1 || line.Length == 0)
        {
            return;
        }

        if (line is "Error Message:" or "Standard Output Messages:" or "Stack Trace:" || line.StartsWith("Failed!"))
        {
            _message = line == "Error Message:";
            _stack = line == "Stack Trace:";
            return;
        }

        if (_stack)
        {
            CaptureFrame(line);
            return;
        }

        if (Details.Count == 0 || _message && Details.Count < 4)
        {
            var excerpt = line.Length <= MessageLimit ? line : line[..MessageLimit] + "...";
            Details.Add(excerpt);
        }
    }

    private void CaptureFrame(string line)
    {
        var match = Regex.Match(line, @"^at .+?\) in (.+:line \d+)$");
        if (match.Success)
        {
            Details.Add(match.Groups[1].Value);
            _stack = false;
        }
    }
}
