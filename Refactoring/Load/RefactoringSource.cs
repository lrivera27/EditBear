using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class RefactoringSource
{
    public required string Text { get; set; }
    public SyntaxTree? Tree { get; set; }
}
