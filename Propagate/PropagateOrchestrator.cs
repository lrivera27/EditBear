using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;

namespace EditBear.Propagate;

internal class PropagateOrchestrator(
    ResolveMappingsUseCase resolveMappings,
    PlanPropertiesUseCase planProperties,
    PlanPropertyMappingsUseCase planMappings,
    ApplyFileEditsUseCase applyEdits)
{
    public PropagateResult Orchestrate(PropagateRequest request)
    {
        var selection = resolveMappings.Execute(request);
        if (selection.Request is not { } targets)
        {
            return PropagateResult.Failure(selection.Error);
        }

        var properties = planProperties.Execute(targets);
        if (!properties.Succeeded)
        {
            return PropagateResult.Failure(properties.Error);
        }

        var mappings = planMappings.Execute(properties, targets);
        if (mappings.ProjectionError.Length > 0)
        {
            return PropagateResult.Failure(mappings.ProjectionError);
        }

        var edits = new List<PlannedSourceEdit> { properties.Model, properties.Dto };
        edits.AddRange(mappings.Edits);
        var check = targets.CheckProject || targets.References.Count > 0;
        var error = check ? CheckChanges(edits, targets.References, selection.Project) : string.Empty;
        if (error.Length > 0)
        {
            return PropagateResult.Failure(error);
        }

        var files = applyEdits.Execute(edits, targets.Preview);
        return new PropagateResult { Names = properties.Names, Files = files, MappingCount = mappings.Edits.Count };
    }

    private static ProjectLoadResult LoadProject(string model, List<string> references)
    {
        var roots = new EditProjectRoots();
        var target = new EditSourceRequest { SourcePath = model };
        var root = roots.Resolve(target, requireCheck: true);
        if (root == null)
        {
            return new ProjectLoadResult { Error = "Choose a C# model in the target project." };
        }

        return RefactorProject.Load(root, references, SourceScope.Project);
    }

    private static string CheckChanges(
        List<PlannedSourceEdit> edits,
        List<string> references,
        RefactorProject? discovered)
    {
        if (discovered != null)
        {
            return Validate(edits, discovered);
        }

        var load = LoadProject(edits[0].SourcePath, references);
        if (load.Project is not { } project)
        {
            return load.Error;
        }

        return Validate(edits, project);
    }

    private static string Validate(List<PlannedSourceEdit> edits, RefactorProject project)
    {
        var changes = new SourceChanges();
        foreach (var edit in edits)
        {
            if (edit.Error.Length > 0)
            {
                return edit.Error;
            }

            var tree = project.Find(edit.SourcePath);
            if (tree == null || changes.Files.ContainsKey(tree))
            {
                return $"Choose distinct files in one C# project. Review '{edit.SourcePath}'.";
            }

            var original = FileContent.Decode(edit.OriginalBytes, edit.Encoding);
            if (tree.GetText().ToString() != original)
            {
                return $"'{edit.SourcePath}' changed while planning. Retry the request.";
            }

            changes.Replace(tree, edit.Content.RemainingSource);
        }

        var error = project.Change(changes);
        return error.Length > 0 ? error : project.Validate();
    }
}
