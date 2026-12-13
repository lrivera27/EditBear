using EditBear.AddDependency;
using EditBear.ChangeSignature;
using EditBear.EditSource;
using EditBear.ExtractInterface;
using EditBear.FileEdits;
using EditBear.FindSymbol;
using EditBear.Rename;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;

namespace EditBear.Refactor;

internal class RefactorOrchestrator
{
    public RefactorResult Orchestrate(
        List<IRefactorStep> steps,
        string root,
        bool preview,
        List<string> references)
    {
        var result = new RefactorResult();
        if (steps.Count == 0 || !Directory.Exists(root))
        {
            result.Files.Error = "Choose at least one operation and an existing root directory.";
            return result;
        }

        var project = RefactorProject.Load(root, references, out var error);
        if (project == null)
        {
            result.Files.Error = error;
            return result;
        }

        try
        {
            foreach (var step in steps)
            {
                var outcome = new RefactorOutcome(step);
                error = Plan(project, outcome);
                if (error.Length > 0)
                {
                    result.Files.Error = error;
                    return result;
                }

                result.Outcomes.Add(outcome);
            }

            result.Files.Error = project.Validate();
            if (!result.Files.Succeeded)
            {
                return result;
            }

            var plans = project.Plans();
            if (plans.Count == 0)
            {
                result.Files.Error = "The requested changes leave the source unchanged.";
                return result;
            }

            result.Files = new ApplyFileEditsUseCase().Execute(plans, preview);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            result.Files.Error = $"Cannot complete refactoring. {exception.Message}";
        }

        return result;
    }

    private static string Plan(RefactorProject project, RefactorOutcome outcome)
    {
        var step = outcome.Step;
        if (step is ExtractInterfaceRequest contract)
        {
            return new ExtractInterfaceUseCase().Execute(project, contract);
        }

        if (step is ProjectEditRequest edit)
        {
            foreach (var group in edit.Groups)
            {
                group.Paths = group.Paths.Select(path => Path.GetFullPath(path, project.Root)).ToList();
            }

            var requests = new ResolveEditTargetsUseCase().Execute(edit.Groups, out var problem);
            if (problem.Length > 0)
            {
                return problem;
            }

            outcome.Edits = requests;
            return new PlanSourceChangesUseCase().Execute(project, requests);
        }

        var selector = step switch
        {
            AddDependencyRequest dependency => dependency.Target,
            RenameRequest rename => rename.Selector,
            ChangeSignatureRequest signature => signature.Selector,
            _ => string.Empty,
        };
        var resolution = new ResolveSymbolUseCase().Execute(selector, project, out var error);
        if (resolution == null)
        {
            return error;
        }

        if (resolution.Incomplete.Length > 0)
        {
            return resolution.Incomplete;
        }

        if (resolution.RenameRestriction.Length > 0)
        {
            return resolution.RenameRestriction;
        }

        switch (step)
        {
            case AddDependencyRequest dependency:
                error = new AddDependencyUseCase().Execute(project, resolution, dependency, out var calls);
                outcome.Plan.Calls = calls;
                return error;
            case RenameRequest rename:
                outcome.Name = resolution.Target.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
                outcome.Plan.Declarations = resolution.Declarations.Count;
                outcome.Plan.InterfaceName = string.Join(", ", resolution.Interfaces);
                if (resolution.Target is IMethodSymbol)
                {
                    outcome.Plan.Calls = resolution.References.Keys.Count(token => CSharpMatches.Classify(token.Parent!) == MatchKind.Call);
                }

                outcome.OtherUses = resolution.References.Count - outcome.Plan.Calls;
                return new RenameUseCase().Execute(project, resolution, rename.NewName);
            case ChangeSignatureRequest signature:
                outcome.Plan = new ChangeSignatureUseCase().Execute(project, resolution, signature);
                return outcome.Plan.Error;
            default:
                return "Unsupported refactoring.";
        }
    }
}
