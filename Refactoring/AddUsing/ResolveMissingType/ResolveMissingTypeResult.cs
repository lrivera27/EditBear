using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ResolveMissingTypeResult
{
    public required SyntaxTree Tree { get; set; }
    public required string Namespace { get; set; }
}
