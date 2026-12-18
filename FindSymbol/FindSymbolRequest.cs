namespace EditBear.FindSymbol;

internal class FindSymbolRequest
{
    public string Command { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public List<string> Selectors { get; set; } = [];
    public List<string> References { get; set; } = [];
    public bool CountOnly { get; set; }
    public bool ExcludeTests { get; set; }
}
