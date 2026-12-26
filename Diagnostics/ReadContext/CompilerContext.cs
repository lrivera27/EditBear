namespace EditBear.Diagnostics;

public class CompilerContext
{
    public required string Diagnostic { get; set; }
    public string? Member { get; set; }
    public int Line { get; set; }
    public int Column { get; set; }
    public List<string> Lines { get; set; } = [];
}
