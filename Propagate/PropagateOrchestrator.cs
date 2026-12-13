using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropagateOrchestrator
{
    public PropagateResult Orchestrate(PropagateRequest request)
    {
        var properties = new PlanPropertiesUseCase().Execute(request);
        if (!properties.Succeeded)
        {
            return PropagateResult.Failure(properties.Error);
        }

        var mappings = new PlanPropertyMappingsUseCase().Execute(properties, request.Mappings);
        if (!mappings.Succeeded)
        {
            return PropagateResult.Failure(mappings.Error);
        }

        var edits = new List<PlannedSourceEdit> { properties.Model, properties.Dto };
        edits.AddRange(mappings.Edits);
        var files = new ApplyFileEditsUseCase().Execute(edits, request.Preview);
        return new PropagateResult { PropertyName = properties.Name, Files = files };
    }
}
