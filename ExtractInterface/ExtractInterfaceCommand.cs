namespace EditBear.ExtractInterface;

internal static class ExtractInterfaceCommand
{
    public static ExtractInterfaceRequest? Parse(List<string> arguments)
    {
        if (arguments is not [_, var source, var contract]
            || !contract.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || !IsSibling(source, contract))
        {
            return null;
        }

        return new ExtractInterfaceRequest { Source = source, Name = Path.GetFileNameWithoutExtension(contract) };
    }

    private static bool IsSibling(string source, string contract)
    {
        if (Path.GetFileName(contract) == contract)
        {
            return true;
        }

        if (contract.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(".."))
        {
            return false;
        }

        try
        {
            var sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(source));
            var contractDirectory = Path.GetDirectoryName(Path.GetFullPath(contract));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(sourceDirectory, contractDirectory, comparison);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
