namespace EditBear.Discovery;

internal static class SourceFileExtensions
{
    public static bool HasSourceFileExtension(this string path)
    {
        var extension = Path.GetExtension(path);

        return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
    }
}
