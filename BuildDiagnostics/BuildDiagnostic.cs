using System.Text.RegularExpressions;

namespace EditBear.BuildDiagnostics;

internal static class BuildDiagnostic
{
    private static readonly Regex Diagnostic = new(@"\b(error|warning)(?: +\w+)? *:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string? Severity(string text)
    {
        if (!text.Contains("error", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("warning", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Diagnostic.Match(text);
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
    }

    public static string? SingleError(TextReader input)
    {
        string? error = null;
        while (input.ReadLine() is { } line)
        {
            var text = line.Trim();
            if (Severity(text) != "error")
            {
                continue;
            }

            if (error != null && error != text)
            {
                return null;
            }

            error = text;
        }

        return error;
    }
}
