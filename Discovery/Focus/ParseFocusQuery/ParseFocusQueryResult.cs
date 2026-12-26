namespace EditBear.Discovery;

public class ParseFocusQueryResult : IFileSearch
{
    public required DirectoryInfo Directory { get; set; }
    public required FocusTerms Terms { get; set; }
    public string ScanPath => Directory.FullName;
    public SourceScope ScanScope => SourceScope.Checkout;
    public bool ExcludeTests => false;
}
