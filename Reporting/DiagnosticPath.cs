namespace EditBear.Reporting;

internal static class DiagnosticPath
{
    // Only trim a complete working directory prefix. Never resolve paths from an external log
    public static string Relative(string text)
    {
        var directory = Environment.CurrentDirectory;
        var prefix = Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var relative = text.StartsWith(prefix, comparison) ? text[prefix.Length..] : text;
        if (!relative.EndsWith("proj]", StringComparison.OrdinalIgnoreCase))
        {
            return relative;
        }

        var project = relative.LastIndexOf(" [", StringComparison.Ordinal);
        if (project == -1 || !relative.AsSpan(project + 2).StartsWith(prefix, comparison))
        {
            return relative;
        }

        return relative.Remove(project + 2, prefix.Length);
    }
}
