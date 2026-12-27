namespace EditBear.Refactoring;

public class MemberOrchestrator(
    ParseMemberArgumentsUseCase parseArguments,
    SelectMembersUseCase selectMembers,
    PrepareParameterGroupUseCase prepareGroup,
    GroupParametersUseCase groupParameters,
    ResolveThreadParameterUseCase resolveParameter,
    ThreadParameterUseCase threadParameter,
    ChangeMembersUseCase changeMembers,
    DescribeMemberChangesUseCase describeChanges) : IOrchestrator<RefactoringStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(RefactoringStepRequest request)
    {
        // Parse the requested member change and optional match count
        var parsed = parseArguments.Execute(request);

        if (parsed is not Result<MemberArguments>.Success { Value: var options })
            return parsed.PropagateFailure<RefactoringStepResult>();

        // Resolve the selector against the current project snapshot
        var selected = selectMembers.Execute(parsed, request.Project);

        if (options.Operation == "--group")
        {
            // Validate the parameter range and plan the new class file
            var group = prepareGroup.Execute(selected, options);

            // Replace the grouped parameters, their uses and their call arguments
            return groupParameters.Execute(group, request.Project);
        }

        if (options.Operation == "--thread")
        {
            // Find the placeholder and infer the type of the new parameter
            var parameter = resolveParameter.Execute(selected, options);

            // Follow callers until each path can supply the parameter
            return threadParameter.Execute(parameter, request.Project);
        }

        // Plan declarations and bound uses in selector order
        var changes = changeMembers.Execute(selected, options);

        // Describe the full selection only after every member has a valid plan
        return describeChanges.Execute(changes, options);
    }
}
