using EditBear.Reporting;

namespace EditBear.BuildDiagnostics;

internal class TestDetails
{
    private string? _warning;
    private int _warnings;
    private string? _error;
    private string? _failedTest;
    private bool _firstFailure;
    private bool _readingMessage;
    private bool _readingStack;
    private string? _location;
    private readonly List<string> _message = [];

    public bool HasError => _error != null || _failedTest != null;

    public void Collect(string text)
    {
        if (text.StartsWith("Failed ", StringComparison.Ordinal) && text.EndsWith(']'))
        {
            _firstFailure = _failedTest == null;
            _failedTest ??= text;
            return;
        }

        if (text is "Build FAILED." or "Test Run Failed." || text.StartsWith("Test Run Aborted", StringComparison.OrdinalIgnoreCase))
        {
            _error ??= text;
            return;
        }

        if (_firstFailure && ReadFailure(text))
        {
            return;
        }

        var severity = BuildDiagnostic.Severity(text);
        if (severity == null || text == "Error Message:")
        {
            return;
        }

        if (severity == "warning")
        {
            _warning ??= text;
            _warnings++;
            return;
        }

        _error ??= text;
    }

    private bool ReadFailure(string text)
    {
        if (text is "Error Message:" or "Stack Trace:" or "Standard Output Messages:" or "Standard Error Messages:")
        {
            _readingMessage = text == "Error Message:";
            _readingStack = text == "Stack Trace:";
            return true;
        }

        // Assertions and console output can quote other stack frames
        if (_readingStack && text.StartsWith("at ", StringComparison.Ordinal))
        {
            _location ??= SourceLocation(text);
            return true;
        }

        const int maximumMessageLines = 4;
        if (_readingMessage && _message.Count < maximumMessageLines)
        {
            _message.Add(text);
            return true;
        }

        return false;
    }

    private static string? SourceLocation(string frame)
    {
        // A path can itself contain " in ". Keep it as log text without opening the file
        const string separator = ") in ";
        const string lineMarker = ":line ";
        var method = frame.IndexOf(separator, StringComparison.Ordinal);
        var line = frame.LastIndexOf(lineMarker, StringComparison.Ordinal);
        if (method < 0 || line <= method + separator.Length)
        {
            return null;
        }

        var number = frame.AsSpan(line + lineMarker.Length);
        return int.TryParse(number, out var value) && value > 0 ? frame[(method + separator.Length)..] : null;
    }

    public void Print(TextWriter output)
    {
        if (_warning != null)
        {
            var more = _warnings > 1 ? $" (+{_warnings - 1} more)" : string.Empty;
            var warning = Shorten(_warning);
            output.WriteLine(warning + more);
        }

        if (_error != null)
        {
            var error = Shorten(_error);
            output.WriteLine(error);
        }

        if (_failedTest == null)
        {
            return;
        }

        var test = Shorten(_failedTest);
        output.WriteLine(test);
        foreach (var line in _message)
        {
            var message = Shorten(line);
            output.WriteLine(message);
        }

        if (_location != null)
        {
            var location = Shorten(_location);
            output.WriteLine(location);
        }
    }

    private static string Shorten(string text)
    {
        const int maximumCharacters = 240;
        var relative = DiagnosticPath.Relative(text);
        return relative.Length <= maximumCharacters ? relative : relative[..maximumCharacters] + "...";
    }
}
