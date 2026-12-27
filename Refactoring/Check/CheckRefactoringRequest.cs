using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactoring;

public class CheckRefactoringRequest
{
    public required CSharpCompilation Original { get; set; }
    public required RefactoringProject Project { get; set; }
    public required HashSet<string> FormatPaths { get; set; }
}
