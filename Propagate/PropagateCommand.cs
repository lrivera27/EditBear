using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.Propagate;

internal class PropagateCommand(PropagateOrchestrator workflow)
{
    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        var request = Parse(arguments, references);
        if (request == null)
        {
            Console.Error.WriteLine("Usage: propagate Model.cs Dto.cs --properties 'string Title' ... --map Map.cs ... [--set Dto.Title 'value.Trim()'] --preview|--apply");
            Console.Error.WriteLine("Or use type names: propagate Model Dto --properties 'string Title' --map-all [--root DIR] --preview|--apply");
            return 1;
        }

        var result = workflow.Orchestrate(request);
        string? report = null;
        if (summary != null)
        {
            var mappings = WriteSummary.Count(result.MappingCount, "mapping file");
            var label = result.Names.Count == 1 ? result.Names[0] : $"{result.Names.Count} properties";
            report = summary.Format(result.Files, $"propagated {label} through the model, DTO and {mappings}");
        }

        return FileEditReport.Print(result.Files, Environment.CurrentDirectory, request.Preview, report);
    }

    private static PropagateRequest? Parse(List<string> arguments, List<string> references)
    {
        if (arguments.Count < 7 || arguments[^1] is not ("--preview" or "--apply"))
        {
            return null;
        }

        var request = new PropagateRequest { Preview = arguments[^1] == "--preview", References = references };
        if (arguments is [_, var property, var model, var dto, "--map", ..] && dto != "--properties")
        {
            request.Properties = [property];
            request.Model = model;
            request.Dto = dto;
            request.Mappings = arguments[5..^1];
            return request;
        }

        var discover = arguments.Contains("--map-all");
        var map = arguments.IndexOf(discover ? "--map-all" : "--map");
        var end = arguments.Count - 1;
        if (arguments[3] != "--properties" || map < 5 || !discover && map + 1 >= end)
        {
            return null;
        }

        request.Model = arguments[1];
        request.Dto = arguments[2];
        request.Properties = arguments[4..map];
        request.CheckProject = true;
        if (discover)
        {
            var hasRoot = arguments[^3] == "--root";
            request.MappingRoot = hasRoot ? arguments[^2] : ".";
            end -= hasRoot ? 2 : 0;
        }

        var index = map + 1;
        while (!discover && index < end && !arguments[index].StartsWith("--", StringComparison.Ordinal))
        {
            request.Mappings.Add(arguments[index]);
            index++;
        }

        while (index < end)
        {
            if (arguments[index] != "--set" || index + 3 > end
                || !request.Transforms.TryAdd(arguments[index + 1], arguments[index + 2]))
            {
                return null;
            }

            index += 3;
        }

        return request;
    }

    public static PropagateCommand Create()
    {
        var planSourceEdit = new SourceEditPlanner();
        var planChanges = new PlanSourceChangesUseCase(planSourceEdit);
        var resolveMappings = new ResolveMappingsUseCase();
        var planProperties = new PlanPropertiesUseCase(planChanges);
        var planMappings = new PlanPropertyMappingsUseCase(planSourceEdit);
        var applyEdits = ApplyFileEditsUseCase.Create();
        var workflow = new PropagateOrchestrator(resolveMappings, planProperties, planMappings, applyEdits);
        return new PropagateCommand(workflow);
    }
}
