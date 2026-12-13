using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal class CompilationLoad
{
    public CSharpCompilation? Compilation { get; set; }
    public List<string> VisualBasicFiles { get; set; } = [];
    public string Incomplete { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}
