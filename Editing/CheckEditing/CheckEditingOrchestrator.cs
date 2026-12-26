namespace EditBear.Editing;

public class CheckEditingOrchestrator(
    CheckFormattingUseCase checkFormatting,
    ResolveEditProjectsUseCase resolveProjects,
    CheckEditProjectsUseCase checkProjects) : IOrchestrator<CheckEditingRequest, Unit>
{
    public Result<Unit> Orchestrate(CheckEditingRequest request)
    {
        // Reject new formatting defects before looking for projects
        var formatting = checkFormatting.Execute(request.Formatting);

        if (formatting is not Result<Unit>.Success { })
            return formatting.PropagateFailure<Unit>();

        // Resolve each affected C# project once in the original edit order
        var projects = resolveProjects.Execute(request.Selection);

        // Compile the combined changes against the selected project references
        return checkProjects.Execute(projects, request.Selection);
    }
}
