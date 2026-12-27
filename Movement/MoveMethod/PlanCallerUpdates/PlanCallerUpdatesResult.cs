using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class PlanCallerUpdatesResult
{
    public required CSharpCompilation Compilation { get; set; }
    public Dictionary<SyntaxTree, List<int>> CallNamePositions { get; set; } = [];
    public List<SourceChange> Changes { get; set; } = [];
    public required string DestinationPath { get; set; }
    public required string DestinationClass { get; set; }
}
