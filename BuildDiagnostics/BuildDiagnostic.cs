using System.Text.RegularExpressions;

namespace EditBear.BuildDiagnostics;

internal static class BuildDiagnostic
{
    private static readonly Regex Diagnostic = new(@"\b(error|warning)(?: +\w+)? *:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ProjectPrefix = new(@"\A[0-9]+(?::[0-9]+)?>\s*", RegexOptions.CultureInvariant);

    public static string WithoutProjectPrefix(string text)
    {
        // The normal MSBuild logger prefixes live diagnostics with a project number, then repeats them without it
        return text.Length > 0 && char.IsAsciiDigit(text[0]) ? ProjectPrefix.Replace(text, string.Empty, 1) : text;
    }

    public static int? ErrorTotal(string text)
    {
        const string suffix = " Error(s)";
        if (!text.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var digits = text.AsSpan(..^suffix.Length);
        return int.TryParse(digits, out var count) ? count : null;
    }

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
