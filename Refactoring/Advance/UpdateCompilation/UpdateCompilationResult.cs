using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class UpdateCompilationResult
{
    public required RefactoringProject Project { get; set; }
    public required Dictionary<SyntaxTree, SyntaxTree> Updated { get; set; }
    public required Dictionary<SyntaxTree, List<TextChange>> Edits { get; set; }
}
