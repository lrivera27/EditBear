namespace EditBear.Editing;

public class PrepareEditChecksOrchestrator(
    CheckFormattingUseCase checkFormatting,
    ResolveEditProjectsUseCase resolveProjects) : IOrchestrator<CheckEditingRequest, List<EditProject>>
{
    public Result<List<EditProject>> Orchestrate(CheckEditingRequest request)
    {
        // Reject new formatting defects before looking for projects
        var formatting = checkFormatting.Execute(request.Formatting);

        if (formatting is not Result<Unit>.Success { })
            return formatting.PropagateFailure<List<EditProject>>();

        // Resolve each affected C# project once in the original edit order
        return resolveProjects.Execute(request.Selection);
    }
}
