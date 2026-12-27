namespace EditBear.Movement;

public class MoveTypeOrchestrator(
    ParseMoveTypeUseCase parse,
    PrepareTypeMoveUseCase prepare,
    ReadProjectsUseCase readProjects,
    CompileProjectsUseCase compile,
    ResolveTypeMoveUseCase resolve,
    RewriteTypeSourcesUseCase rewrite,
    PlanTypeMoveUseCase plan,
    VerifyTypeMoveUseCase verify) : IOrchestrator<List<string>, MovementPlan>
{
    public Result<MovementPlan> Orchestrate(List<string> arguments)
    {
        // Read the destination namespace and the complete project list
        var parsed = parse.Execute(arguments);

        if (parsed is not Result<ParseMoveTypeResult>.Success { Value.Move: var paths, Value.Projects: var files })
            return parsed.PropagateFailure<MovementPlan>();

        // Validate the paths and capture the original bytes before scanning
        var prepared = prepare.Execute(paths);

        if (prepared is not Result<PrepareTypeMoveResult>.Success { Value: var inputs })
            return prepared.PropagateFailure<MovementPlan>();

        // Load every listed project in argument order
        var projects = readProjects.Execute(files);

        // Establish a clean compilation for every project
        var original = compile.Execute(projects);

        // Locate the class and reject conflicts in the destination
        var move = resolve.Execute(original, inputs);

        // Rewrite namespaces, imports and qualified references
        var sources = rewrite.Execute(original, move);

        // Update project references and collect the complete plan
        var planned = plan.Execute(sources, move);

        if (planned is not Result<PlanTypeMoveResult>.Success { Value.Projects: var proposal })
            return planned.PropagateFailure<MovementPlan>();

        // Rebuild the dependency graph and check all proposed sources
        var rewritten = compile.Execute(proposal);

        // Reject unexpected binding changes before releasing the plan
        return verify.Execute(rewritten, planned);
    }
}
