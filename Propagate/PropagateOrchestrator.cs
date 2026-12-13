using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropagateOrchestrator
{
    public FileEditResult Orchestrate(PropagateRequest request, out string propertyName)
    {
        var properties = new PlanPropertiesUseCase().Execute(request, out var error);
        propertyName = properties?.Name ?? string.Empty;
        if (properties == null)
        {
            return new FileEditResult { Error = error };
        }

        var mappings = new PlanPropertyMappingsUseCase().Execute(properties, request.Mappings, out error);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        var edits = new List<PlannedSourceEdit> { properties.Model, properties.Dto };
        edits.AddRange(mappings);
        return new ApplyFileEditsUseCase().Execute(edits, request.Preview);
    }
}
