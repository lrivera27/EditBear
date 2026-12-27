namespace EditBear;

internal static class SourcePaths
{
    public static StringComparison Comparison { get; } = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public static StringComparer Comparer { get; } = StringComparer.FromComparison(Comparison);

    public static string? ProjectPath(string? include, string directory)
    {
        if (include == null || !include.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            return null;

        var normalized = include.Replace('\\', Path.DirectorySeparatorChar);
        var network = normalized.StartsWith("//") || normalized.StartsWith(@"\\");
        var expression = normalized.IndexOfAny(['\0', '*', '?', '$', ';', '%']) >= 0 || normalized.Contains("@(");

        if (network || expression)
            return null;

        return Path.GetFullPath(normalized, directory);
    }
}
