namespace EditBear.Discovery;

public class ParseFocusQueryResult
{
    public required DirectoryInfo Directory { get; set; }
    public required FocusTerms Terms { get; set; }
}
