using Microsoft.CodeAnalysis.CSharp;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class CheckRefactoringRequest
{
    public required List<CSharpCompilation> Original { get; set; }
    public required RefactoringProject Project { get; set; }
    public required HashSet<string> FormatPaths { get; set; }
    public List<SourceChange>? Expected { get; set; }
}
