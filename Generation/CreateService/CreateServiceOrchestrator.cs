namespace EditBear.Generation;

public class CreateServiceOrchestrator(
    ParseCreateServiceArgumentsUseCase parse,
    LoadServiceProjectUseCase loadProject,
    ReadServiceRegistrationsUseCase readRegistrations,
    ResolveServiceUseCase resolveService,
    PlanServiceUseCase planService,
    CheckGenerationPlanUseCase checkPlan) : IOrchestrator<List<string>, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(List<string> args)
    {
        // Separate the destination and registration options from the composition source
        var parsed = parse.Execute(args);

        if (parsed is not Result<ParseCreateServiceArgumentsResult>.Success
            {
                Value.CompositionPath: var compositionPath,
                Value.Selection: var selection,
                Value.Destination: var destination
            })
            return parsed.PropagateFailure<GenerationPlan>();

        // Compile the project and locate its composition source
        var project = loadProject.Execute(compositionPath);

        // Index direct registrations and existing type names
        var catalog = readRegistrations.Execute(project);

        // Match the example and validate dependencies or the interface consumer
        var service = resolveService.Execute(catalog, selection);

        // Plan the registration, new sources and any constructor injection
        var plan = planService.Execute(service, destination);

        // Compile all proposed changes together before returning the plan
        return checkPlan.Execute(project, plan);
    }
}
