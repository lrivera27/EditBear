namespace EditBear.Discovery;

public class DefinitionsRequest
{
    public List<string> Names { get; set; } = [];
    public string Path { get; set; } = ".";
    public bool ExcludeTests { get; set; }
    public bool CountOnly { get; set; }
}
