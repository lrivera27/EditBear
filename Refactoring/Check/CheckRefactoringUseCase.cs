using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactoring;

public class CheckRefactoringUseCase
{
    public string? Execute(CSharpCompilation original, RefactoringPlan plan)
    {
        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(plan.Compilation);
        return diagnostics.Compare(original, errors);
    }
}
