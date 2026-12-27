namespace EditBear.Generation;

public class CreateClassesOrchestrator(
    ParseCreateClassesArgumentsUseCase parseArguments,
    CreateClassesUseCase createClasses) : IOrchestrator<CreateClassesArguments, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(CreateClassesArguments arguments)
    {
        // Parse each set of class names and options into a request
        var requests = parseArguments.Execute(arguments);

        // Generate the declarations in the requested order
        return createClasses.Execute(requests);
    }
}
