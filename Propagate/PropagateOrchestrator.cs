using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;

namespace EditBear.Propagate;

internal class PropagateOrchestrator(
    PlanPropertiesUseCase planProperties,
    PlanPropertyMappingsUseCase planMappings,
    ApplyFileEditsUseCase applyEdits)
{
    public PropagateResult Orchestrate(PropagateRequest request)
    {
        var properties = planProperties.Execute(request);
        if (!properties.Succeeded)
        {
            return PropagateResult.Failure(properties.Error);
        }

        var mappings = planMappings.Execute(properties, request);
        if (mappings.ProjectionError.Length > 0)
        {
            return PropagateResult.Failure(mappings.ProjectionError);
        }

        var edits = new List<PlannedSourceEdit> { properties.Model, properties.Dto };
        edits.AddRange(mappings.Edits);
        if (request.CheckProject || request.References.Count > 0)
        {
            var error = CheckChanges(edits, request.References);
            if (error.Length > 0)
            {
                return PropagateResult.Failure(error);
            }
        }

        var files = applyEdits.Execute(edits, request.Preview);
        return new PropagateResult { Names = properties.Names, Files = files };
    }

    private static string CheckChanges(List<PlannedSourceEdit> edits, List<string> references)
    {
        var roots = new EditProjectRoots();
        var target = new EditSourceRequest { SourcePath = edits[0].SourcePath };
        var root = roots.Resolve(target, requireCheck: true);
        if (root == null)
        {
            return "Choose a C# model in the target project.";
        }

        var load = RefactorProject.Load(root, references, SourceScope.Project);
        if (load.Project is not { } project)
        {
            return load.Error;
        }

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
