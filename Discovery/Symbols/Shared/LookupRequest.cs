namespace EditBear.Discovery.Symbols;

public class LookupRequest
{
    public string Verb { get; set; } = string.Empty;
    public string Path { get; set; } = ".";
    public string? Project { get; set; }
    public int Line { get; set; }
    public int Column { get; set; }
    public bool CountOnly { get; set; }
    public bool ExcludeTests { get; set; }
    public List<string> Selectors { get; set; } = [];
    public bool RequiresBinding => Verb == "definition" || Selectors.Any(name => name.Contains('.'));
    public string? Error { get; set; }
}
