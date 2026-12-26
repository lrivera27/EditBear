using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class LoadServiceProjectResult
{
    public required CSharpCompilation Compilation { get; set; }
    public required SemanticModel Composition { get; set; }
    public required bool Web { get; set; }
}
