namespace EditBear.ResolveSymbol;

internal class SymbolLookup
{
    public List<SymbolResolution> Matches { get; set; } = [];
    public SymbolResolution? Resolution => Matches is [var only] ? only : null;
    public string Error { get; set; } = string.Empty;
}
