using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PlanDependencyCallsResult
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public List<StatementSyntax> Statements { get; set; } = [];
    public int FactoryBlocks { get; set; }
    public int Count { get; set; }
}
