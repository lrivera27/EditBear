using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MemberRequest
{
    public string Verb { get; set; } = "";
    public string Selector { get; set; } = "";
    public string Pattern { get; set; } = "";
    public string? Rename { get; set; }
    public string? Operation { get; set; }
    public string Value { get; set; } = "";
    public string Argument { get; set; } = "";
    public int Position { get; set; } = -1;
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public List<ISymbol> Members { get; set; } = [];
    public int Declarations { get; set; }
    public int Calls { get; set; }
    public int Other { get; set; }
    public int Replacements { get; set; }
}
