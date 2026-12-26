namespace EditBear.Refactoring;

public class MemberSelector
{
    public required string Text { get; set; }
    public string? Owner { get; set; }
    public required string Pattern { get; set; }
    public string? Signature { get; set; }
    public string? Expected { get; set; }
    public bool RequireWildcardCount { get; set; }
    public bool Wildcard => Pattern.Contains('*') || Pattern.Contains('?');
}
