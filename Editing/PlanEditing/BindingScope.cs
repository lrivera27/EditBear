using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class BindingScope
{
    public required List<SourceChange> Changes { get; set; }
    public bool InMemory { get; set; }
    public ProjectScope ProjectsByFolder { get; set; } = new();
    public EditCompilation Metadata { get => field ??= new(); set; }
    public Dictionary<string, CSharpCompilation> Projects { get => field ??= new(SourcePaths.Comparer); set; }
    public Dictionary<string, SyntaxTree> PreviousTrees { get => field ??= new(SourcePaths.Comparer); set; }
    public Dictionary<string, CSharpEditSource> Sources { get => field ??= new(SourcePaths.Comparer); set; }
}
