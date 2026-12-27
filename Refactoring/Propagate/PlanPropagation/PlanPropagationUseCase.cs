namespace EditBear.Refactoring;

public class PlanPropagationUseCase : IUseCase<PlanPropagationRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(PlanPropagationRequest request)
    {
        // Give the two model paths priority while keeping other files in project order
        var models = request.Declarations
            .Select(edit => edit.Tree.FilePath)
            .ToList();

        // Count a mapper once even if it contains both directions or several insertions
        var mappings = request.Mappings
            .Select(edit => edit.Tree)
            .Distinct()
            .Count(tree => !models.Contains(tree.FilePath));

        // Report a single propagation for the complete batch
        var properties = request.Names.Count == 1 ? request.Names[0] : $"{request.Names.Count} properties";
        var paths = mappings == 1 ? "1 mapping file" : $"{mappings} mapping files";
        var result = new RefactoringStepResult
        {
            Edits = [.. request.Declarations, .. request.Mappings],
            PreferredOrder = models,
            Summary = [$"propagated {properties} through the model, DTO and {paths}"]
        };

        return new Result<RefactoringStepResult>.Success(result);
    }
}
