namespace EditBear.BuildDiagnostics;

internal class BuildMessages(bool includeContext, bool compact)
{
    private readonly DiagnosticContext? _context = includeContext ? new DiagnosticContext() : null;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly DiagnosticExamples _warnings = new();
    private readonly DiagnosticExamples _errors = new();

    public bool HasErrors { get; private set; }

    public void Collect(string text, TextWriter output)
    {
        var severity = BuildDiagnostic.Severity(text);
        if (severity == null)
        {
            return;
        }

        if (severity == "error")
        {
            HasErrors = true;
            _context?.Consider(text);
        }

        if (_context != null || !_seen.Add(text))
        {
            return;
        }

        if (!compact)
        {
            output.WriteLine(text);
            return;
        }

        var examples = severity == "error" ? _errors : _warnings;
        examples.Add(text);
    }

    public void Print(TextWriter output)
    {
        _context?.Print(output);
        _warnings.Print(output);
        _errors.Print(output);
    }
}
