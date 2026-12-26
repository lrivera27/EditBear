namespace EditBear.Refactoring;

public class PropagateOrchestrator(
    ParsePropagationUseCase parse,
    ResolvePropagationUseCase resolve,
    DeclarePropertiesUseCase declare,
    MapPropertiesUseCase map,
    PlanPropagationUseCase plan) : IOrchestrator<RefactoringStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(RefactoringStepRequest request)
    {
        // Separate class selectors, property declarations, mapper files and overrides
        var parsed = parse.Execute(request.Arguments);

        // Bind both models and validate the property and mapping selections
        var resolved = resolve.Execute(parsed, request.Project);

        // Check both classes for conflicts and plan their property declarations
        var declarations = declare.Execute(resolved, request.Project);

        if (declarations is not Result<DeclarePropertiesResult>.Success { Value: var models })
            return declarations.PropagateFailure<RefactoringStepResult>();

        // Extend every matching projection and require all overrides to be used
        var mappings = map.Execute(resolved, request.Project);

        // Combine the edits and report model files before mapping files
        return plan.Execute(mappings, models);
    }
}
