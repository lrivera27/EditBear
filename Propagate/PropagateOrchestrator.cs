using EditBear.FileEdits;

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

        var mappings = planMappings.Execute(properties, request.Mappings);
        if (mappings.ProjectionError.Length > 0)
        {
            return PropagateResult.Failure(mappings.ProjectionError);
        }

        var edits = new List<PlannedSourceEdit> { properties.Model, properties.Dto };
        edits.AddRange(mappings.Edits);
        var files = applyEdits.Execute(edits, request.Preview);
        return new PropagateResult { PropertyName = properties.Name, Files = files };
    }
}
