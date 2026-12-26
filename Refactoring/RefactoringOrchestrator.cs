using EditBear.Editing;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
    public string? Orchestrate(RefactoringPlan plan, List<string> options)
    {
        var original = plan.Compilation;
        if (original.SyntaxTrees.Any(t => t.GetRoot().DescendantTrivia().Any(v => v.GetStructure() is IfDirectiveTriviaSyntax)))
        {
            return "Review conditional compilation before refactoring.";
        }

        if (original.GetParseDiagnostics().Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error))
        {
            return "Fix syntax errors before refactoring.";
        }

        var grouped = options[0] == "refactor";
        var steps = grouped ? options[1..] : options;
        do
        {
            var split = grouped ? steps.IndexOf("--then") : -1;
            var step = split < 0 ? steps : steps[..split];
            if (step.Count == 0 || split == steps.Count - 1)
            {
                return "Invalid refactoring step.";
            }

            plan.Edits.Clear();
            var checks = new List<BindingCheck>();
            var failure = Step(plan, step, checks);
            if (failure != null)
            {
                return failure;
            }

            plan.Advance();
            var bindingError = bindings.Execute(plan, checks);
            if (bindingError != null)
            {
                return bindingError;
            }

            steps = split < 0 ? [] : steps[(split + 1)..];
        }
        while (steps.Count != 0);

        return check.Execute(original, plan);
    }

    private string? Edit(RefactoringPlan plan, List<string> arguments)
    {
        var mode = plan.Apply ? "--apply" : "--preview";
        var edit = parseEditing.Execute([.. arguments, mode], plan.Root);
        if (edit.Error != null)
        {
            return edit.Error;
        }

        var paths = plan.Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in edit.Groups)
        {
            group.Paths = group.Paths.Select(path => Path.GetFullPath(path, plan.Root)).ToList();
            if (!group.Paths.All(paths.Contains))
            {
                return "An edit must stay within the current source scope.";
            }
        }

        var planned = planEditing.Execute(edit, plan.Files);

        if (planned is Result<List<Writing.SourceChange>>.Failure failure)
        {
            return failure.Error;
        }

        var summary = new EditSummary();
        var action = summary.Describe(edit);
        plan.Summary.Add(action);
        plan.Messages.AddRange(edit.Messages);
        return plan.AcceptEdits();
    }

    private string? Step(RefactoringPlan plan, List<string> args, List<BindingCheck> checks)
    {
        switch (args[0])
        {
            case "edit":
                return Edit(plan, args);
            case "rename" or "change-signature" or "change-calls":
                var request = new MemberRequest();
                var error = select.Execute(plan, args, request);
                if (error != null)
                {
                    return error;
                }

                return request.Operation switch
                {
                    "--group" => group.Execute(plan, request, checks),
                    "--thread" => thread.Execute(plan, request, checks),
                    _ => change.Execute(plan, request, checks)
                };
            case "add-dependency" or "inject":
                var dependency = new DependencyRequest();
                var dependencyError = parseDependency.Execute(plan, args, dependency);
                if (dependencyError != null)
                {
                    return dependencyError;
                }

                return addDependency.Execute(plan, dependency);
            case "propagate":
                return propagate.Execute(plan, args);
            case "add-using":
                return imports.Execute(plan, args, checks);
            case "extract-interface":
                return extract.Execute(plan, args);
            default:
                return "Invalid refactoring operation.";
        }
    }
}
