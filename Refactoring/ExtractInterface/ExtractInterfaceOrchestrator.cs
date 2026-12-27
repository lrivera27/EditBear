namespace EditBear.Refactoring;

public class ExtractInterfaceOrchestrator(
    ResolveInterfaceSourceUseCase resolveSource,
    ExtractInterfaceUseCase extractInterface) : IOrchestrator<RefactoringStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(RefactoringStepRequest request)
    {
        // Find the public class and verify the sibling interface destination
        var source = resolveSource.Execute(request);

        // Generate the interface and add it to the class in the same step
        return extractInterface.Execute(source, request.Project);
    }
}
