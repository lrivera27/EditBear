namespace EditBear.Discovery.Symbols;

public class ResolveCallerResult
{
    public required string LibraryPath { get; set; }
    public required List<string> Paths { get; set; }
    public bool ImplicitUsings { get; set; }
}
