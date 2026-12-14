using System.Text.RegularExpressions;

namespace EditBear.BuildDiagnostics;

internal class SummarizeBuildUseCase
{
    private static readonly Regex Diagnostic = new(@"\b(error|warning)(?: +\w+)? *:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string? SingleError(TextReader input)
    {
        string? error = null;
        while (input.ReadLine() is { } line)
        {
            var text = line.Trim();
            var match = Diagnostic.Match(text);
            if (!match.Groups[1].Value.Equals("error", StringComparison.OrdinalIgnoreCase))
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

    public int Execute(TextReader input, TextWriter output, bool includeContext)
    {
        var context = includeContext ? new DiagnosticContext() : null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var succeeded = false;
        var failed = false;
        while (input.ReadLine() is { } line)
        {
            var text = line.Trim();
            succeeded |= text == "Build succeeded.";
            failed |= text == "Build FAILED.";
            var match = Diagnostic.Match(text);
            if (!match.Success)
            {
                continue;
            }

            if (match.Groups[1].Value.Equals("error", StringComparison.OrdinalIgnoreCase))
            {
                failed = true;
                context?.Consider(text);
            }

            if (context == null && seen.Add(text))
            {
                output.WriteLine(text);
            }
        }

        context?.Print(output);

        // A pipe does not preserve the upstream process exit code
        if (!succeeded && !failed)
        {
            output.WriteLine("Unknown build result. Check the original output and exit code.");
            return 1;
        }

        output.WriteLine(failed ? "Build FAILED." : "Build succeeded.");
        return failed ? 1 : 0;
    }
}
