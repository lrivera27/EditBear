using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringOrchestrator(
    ParseEditingUseCase parseEditing,
    PlanEditingUseCase planEditing,
    PropagateUseCase propagate,
    ParseDependencyUseCase parseDependency,
    AddDependencyUseCase addDependency,
    GroupParametersUseCase group,
    ThreadParameterUseCase thread,
    SelectMembersUseCase select,
    ChangeMembersUseCase change,
    AddUsingUseCase imports,
    ExtractInterfaceUseCase extract,
    CheckBindingsUseCase bindings,
    CheckRefactoringUseCase check)
{
    public Result<RefactoringPlan> Orchestrate(RefactoringPlan plan, List<string> options)
    {
        var original = plan.Compilation;

        var grouped = options[0] == "refactor";
        var steps = grouped ? options[1..] : options;
        do
        {
            var split = grouped ? steps.IndexOf("--then") : -1;
            var step = split < 0 ? steps : steps[..split];
            if (step.Count == 0 || split == steps.Count - 1)
            {
                return new Result<RefactoringPlan>.Failure("Invalid refactoring step.");
            }

            plan.Edits.Clear();
            var checks = new List<BindingCheck>();
            var stepResult = Step(plan, step, checks);

            if (stepResult is Result<RefactoringPlan>.Failure)
            {
                return stepResult;
            }

            plan.Advance();
            var bindingResult = bindings.Execute(plan, checks);
            if (bindingResult is Result<RefactoringPlan>.Failure)
            {
                return bindingResult;
            }

            steps = split < 0 ? [] : steps[(split + 1)..];
        }
        while (steps.Count != 0);

        return check.Execute(original, plan);
    }

    private Result<RefactoringPlan> Edit(RefactoringPlan plan, List<string> arguments)
    {
        var mode = plan.Apply ? "--apply" : "--preview";
        var input = new ParseEditingRequest { Arguments = [.. arguments, mode], Root = plan.Root };

        // Parse edit arguments relative to the selected source root
        var parsed = parseEditing.Execute(input);

        if (parsed is not Result<EditingRequest>.Success { Value: var edit })
            return parsed.PropagateFailure<RefactoringPlan>();

        // Plan the edit against the current sources
        var planned = planEditing.Execute(parsed, plan.Files);

        if (planned is not Result<EditingPlan>.Success { Value: var edits })
            return planned.PropagateFailure<RefactoringPlan>();

        var error = plan.AcceptEdits(edit, edits);

        return Result<RefactoringPlan>.FromValidation(plan, error);
    }

    private Result<RefactoringPlan> Step(RefactoringPlan plan, List<string> args, List<BindingCheck> checks)
    {
        switch (args[0])
        {
            case "edit":
                return Edit(plan, args);
            case "rename" or "change-signature" or "change-calls":
                var selection = select.Execute(plan, args);

                if (selection is not Result<MemberRequest>.Success { Value: var request })
                {
                    return new Result<RefactoringPlan>.Failure(((Result<MemberRequest>.Failure)selection).Error);
                }

                return request.Operation switch
                {
                    "--group" => group.Execute(plan, request, checks),
                    "--thread" => thread.Execute(plan, request, checks),
                    _ => change.Execute(plan, request, checks)
                };
            case "add-dependency" or "inject":
                var parsed = parseDependency.Execute(plan, args);

                if (parsed is not Result<DependencyRequest>.Success { Value: var dependency })
                {
                    return new Result<RefactoringPlan>.Failure(((Result<DependencyRequest>.Failure)parsed).Error);
                }

                return addDependency.Execute(plan, dependency);
            case "propagate":
                return propagate.Execute(plan, args);
            case "add-using":
                return imports.Execute(plan, args, checks);
            case "extract-interface":
                return extract.Execute(plan, args);
            default:
                return new Result<RefactoringPlan>.Failure("Invalid refactoring operation.");
        }
    }
}
