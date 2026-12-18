using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;

namespace EditBear.Refactor;

internal class RefactorOrchestrator(
    ResolveEditTargetsUseCase resolveTargets,
    PlanSourceChangesUseCase planChanges,
    ResolveSymbolUseCase resolveSymbol,
    ExtractInterfaceUseCase extractInterface,
    AddDependencyUseCase addDependency,
    SharedDependencyUseCase sharedDependency,
    ChangeSignatureUseCase changeSignature,
    RenameUseCase rename,
    ApplyFileEditsUseCase applyEdits)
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

        var load = RefactorProject.Load(root, references);
        if (load.Project is not { } project)
        {
            result.Files.Error = load.Error;
            return result;
        }

        try
        {
            result.Files.Error = PlanSteps(project, steps, result.Outcomes);
            if (result.Files.Error.Length > 0)
            {
                return result;
            }

            result.Files.Error = project.Validate();
            if (result.Files.Error.Length > 0)
            {
                return result;
            }

            var plans = project.Plans();
            if (plans.Count == 0)
            {
                result.Files.Error = "The requested changes leave the source unchanged.";
                return result;
            }

            result.Files = applyEdits.Execute(plans, preview);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            result.Files.Error = $"Cannot complete refactoring. {exception.Message}";
        }

        return result;
    }

    private string PlanSteps(RefactorProject project, List<IRefactorStep> steps, List<RefactorOutcome> outcomes)
    {
        foreach (var step in steps)
        {
            var outcome = new RefactorOutcome(step);
            var error = step switch
            {
                ExtractInterfaceRequest contract => extractInterface.Execute(project, contract),
                ProjectEditRequest edit => PlanEdits(project, edit, outcome),
                SharedDependencyRequest shared => PlanSharedDependency(project, shared, outcome),
                _ => PlanSymbolChange(project, outcome),
            };
            if (error.Length > 0)
            {
                return error;
            }

            outcomes.Add(outcome);
        }

        return string.Empty;
    }

    private string PlanSharedDependency(
        RefactorProject project,
        SharedDependencyRequest request,
        RefactorOutcome outcome)
    {
        outcome.Plan = sharedDependency.Execute(project, request);
        return outcome.Plan.Error;
    }

    private string PlanEdits(RefactorProject project, ProjectEditRequest edit, RefactorOutcome outcome)
    {
        foreach (var group in edit.Groups)
        {
            group.Paths = group.Paths.Select(path => Path.GetFullPath(path, project.Root)).ToList();
        }

        var targets = resolveTargets.Execute(edit.Groups);
        if (targets.Error.Length > 0)
        {
            return targets.Error;
        }

        outcome.Edits = targets.Requests;
        var error = planChanges.Execute(project, targets.Requests);
        if (error.Length > 0)
        {
            return error;
        }

        return ReplacementTotal.Validate(targets.Requests);
    }

    private string PlanSymbolChange(RefactorProject project, RefactorOutcome outcome)
    {
        var step = outcome.Step;
        var selector = step switch
        {
            AddDependencyRequest dependency => dependency.Target,
            RenameRequest rename => rename.Selector,
            ChangeSignatureRequest signature => signature.Selector,
            _ => string.Empty,
        };
        var expand = step is RenameRequest { Pattern: not null };
        var threading = step is ChangeSignatureRequest { Operation: MethodEdit.ThreadParameter };
        var lookups = resolveSymbol.Execute([selector], project, expand, includeNameOf: !threading);
        var lookup = lookups[0];
        if (lookup.Error.Length > 0)
        {
            return lookup.Error;
        }

        var resolutions = lookup.Matches;
        foreach (var resolution in resolutions)
        {
            if (resolution.Incomplete.Length > 0)
            {
                return resolution.Incomplete;
            }

            if (resolution.RenameRestriction.Length > 0)
            {
                return resolution.RenameRestriction;
            }
        }

        if (step is AddDependencyRequest injection)
        {
            outcome.Plan = addDependency.Execute(project, resolutions[0], injection);
            return outcome.Plan.Error;
        }

        return PlanSignatureAndRename(project, resolutions, outcome);
    }

    private string PlanSignatureAndRename(
        RefactorProject project,
        List<SymbolResolution> resolutions,
        RefactorOutcome outcome)
    {
        var step = outcome.Step;

        // A signature change and a rename can share the original symbols, spans and binding check
        var changes = new SourceChanges();
        var names = resolutions.Select(item => item.Target.Name).ToList();
        if (step is ChangeSignatureRequest method)
        {
            var target = resolutions[0];
            outcome.Plan = changeSignature.Execute(project, target, method, changes);
        }

        if (outcome.Plan.Error.Length > 0)
        {
            return outcome.Plan.Error;
        }

        names.AddRange(outcome.Plan.BindingNames);
        var request = step switch
        {
            RenameRequest direct => direct,
            ChangeSignatureRequest { NewMethodName: { } name } signature =>
                new RenameRequest { Selector = signature.Selector, NewName = name },
            _ => null,
        };
        var error = request == null ? string.Empty : rename.Execute(resolutions, request, changes, names);
        if (error.Length > 0)
        {
            return error;
        }

        if (request != null)
        {
            outcome.RecordRename(resolutions);
        }

        var changeError = project.Change(changes);
        if (changeError.Length > 0)
        {
            return changeError;
        }

        return BindingCheck.Verify(resolutions[0].Snapshot, project, changes, names);
    }
}
