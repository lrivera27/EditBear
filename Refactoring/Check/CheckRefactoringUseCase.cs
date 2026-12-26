using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactoring;

public class CheckRefactoringUseCase
{
    public Result<RefactoringPlan> Execute(CSharpCompilation original, RefactoringPlan plan)
    {
        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(plan.Compilation);
        return Result<RefactoringPlan>.FromValidation(plan, diagnostics.Compare(original, errors));
    }
}
