using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DependencyArgument
{
    public required string Value { get; set; }
    public StatementSyntax? Statement { get; set; }
    public BlockSyntax? Block { get; set; }
}
