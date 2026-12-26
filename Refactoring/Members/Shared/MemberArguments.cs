namespace EditBear.Refactoring;

public class MemberArguments
{
    public required string Verb { get; set; }
    public required MemberSelector Selector { get; set; }
    public string? Rename { get; set; }
    public string? Operation { get; set; }
    public string Value { get; set; } = "";
    public string Argument { get; set; } = "";
    public int? Position { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
}
