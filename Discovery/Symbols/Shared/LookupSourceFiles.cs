namespace EditBear.Discovery.Symbols;

public class LookupSourceFiles
{
    public bool IsSource(string path)
    {
        var extension = Path.GetExtension(path);

        return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
    }
}
