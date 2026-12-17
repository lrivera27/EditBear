using EditBear.CreateClasses;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.CreateService;

internal class CreateServiceCommand(CreateServiceOrchestrator service)
{
    public static CreateServiceCommand Create()
    {
        var classes = new CreateClassesUseCase();
        var planClass = new PlanClassFilesUseCase();
        var source = new PlanSourceEditUseCase();
        var planFiles = new PlanFileExtractionUseCase(source);
        var apply = ApplyFileEditsUseCase.Create();
        var service = new CreateServiceOrchestrator(classes, planClass, planFiles, source, apply);
        return new CreateServiceCommand(service);
    }

    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        var wiring = arguments is [_, _, _, _, _, _, "--interface", _, "--into", _, _];
        if (arguments is not [_, var file, var space, "--like", var composition, var example, .., "--preview" or "--apply"]
            || !wiring && arguments is not [_, _, _, _, _, _, "--inject", _, .., _]
            || !file.EndsWith(".cs", StringComparison.Ordinal) || !composition.EndsWith(".cs", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: create-service File.cs Namespace --like Program.cs Example (--inject Dependency [...] | --interface Name --into Consumer) --preview|--apply");
            return 1;
        }

        var request = new CreateServiceRequest
        {
            File = file,
            Namespace = space,
            Composition = composition,
            Example = example,
            Interface = wiring ? arguments[7] : null,
            Consumer = wiring ? arguments[9] : null,
            Dependencies = wiring ? [] : arguments[7..^1],
            References = references,
        };
        var preview = arguments[^1] == "--preview";
        var result = service.Orchestrate(request, preview);
        var report = summary?.Format(result, "created and registered 1 service");
        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report);
    }
}
