using EditBear.Reporting;

namespace EditBear.BuildDiagnostics;

internal class DiagnosticExamples
{
    private string? _first;
    private int _count;

    public void Add(string text)
    {
        _first ??= text;
        _count++;
    }

    public void Print(TextWriter output)
    {
        if (_first == null)
        {
            return;
        }

        var example = Shorten(_first);
        var more = _count > 1 ? $" (+{_count - 1} more)" : string.Empty;
        output.WriteLine(example + more);
    }

    public static string Shorten(string text)
    {
        const int maximumCharacters = 240;
        var relative = DiagnosticPath.Relative(text);
        return relative.Length <= maximumCharacters ? relative : relative[..maximumCharacters] + "...";
    }
}
