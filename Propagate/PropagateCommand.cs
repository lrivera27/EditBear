using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.Propagate;

internal class PropagateCommand(PropagateOrchestrator workflow)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        if (arguments is not [_, var property, var model, var dto, "--map", _, .., "--preview" or "--apply"])
        {
            Console.Error.WriteLine("Usage: propagate 'string Title' Model.cs Dto.cs --map Mapping.cs [More.cs ...] --preview|--apply");
            return 1;
        }

        var request = new PropagateRequest
        {
            Property = property,
            Model = model,
            Dto = dto,
            Mappings = arguments[5..^1],
            Preview = arguments[^1] == "--preview",
        };

        var result = workflow.Orchestrate(request);
        string? report = null;
        if (summary != null)
        {
            var mappings = WriteSummary.Count(request.Mappings.Count, "mapping file");
            report = summary.Format(result.Files, $"propagated {result.PropertyName} through the model, DTO and {mappings}");
        }

        return FileEditReport.Print(result.Files, Environment.CurrentDirectory, request.Preview, report);
    }

    public static PropagateCommand Create()
    {
        var planSourceEdit = new PlanSourceEditUseCase();
        var planChanges = new PlanSourceChangesUseCase(planSourceEdit);
        var planProperties = new PlanPropertiesUseCase(planChanges);
        var planMappings = new PlanPropertyMappingsUseCase(planSourceEdit);
        var applyEdits = ApplyFileEditsUseCase.Create();
        var workflow = new PropagateOrchestrator(planProperties, planMappings, applyEdits);
        return new PropagateCommand(workflow);
    }
}
