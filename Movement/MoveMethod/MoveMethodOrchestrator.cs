namespace EditBear.Movement;

public class MoveMethodOrchestrator(
    ParseMoveMethodUseCase parse,
    ReadClassesUseCase readClasses,
    SelectMethodsUseCase selectMethods,
    PlanMethodMoveUseCase planMethodMove,
    BindCallerProjectUseCase bindProject,
    PlanCallerUpdatesUseCase planUpdates,
    VerifyCallerUpdatesUseCase verifyUpdates) : IOrchestrator<MoveMethodArguments, MovementPlan>
{
    public Result<MovementPlan> Orchestrate(MoveMethodArguments arguments)
    {
        // Separate the file paths, selectors and placement options
        var parsed = parse.Execute(arguments);

        if (parsed is not Result<ParseMoveMethodResult>.Success
            {
                Value.Files: var files,
                Value.Selection: var selection,
                Value.UpdateCallers: var updateCallers
            })
            return parsed.PropagateFailure<MovementPlan>();

        // Read the two classes from distinct C# files
        var classes = readClasses.Execute(files);

        // Resolve the whole selection and anchor before formatting any methods
        var methods = selectMethods.Execute(classes, selection);

        if (!updateCallers)
            // Check syntax in both files without scanning the project
            return planMethodMove.Execute(methods);

        // Bind the selected static method in the complete project
        var project = bindProject.Execute(methods);

        // Rewrite direct calls and move the declaration in one plan
        var updates = planUpdates.Execute(project, methods);

        // Check the proposed compilation and compare the method's dependencies
        return verifyUpdates.Execute(updates, project);
    }
}
