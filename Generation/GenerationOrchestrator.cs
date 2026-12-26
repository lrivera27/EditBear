namespace EditBear.Generation;

public class GenerationOrchestrator(
    CreateClassesUseCase classes,
    ParseExtractTypesArgumentsUseCase parse,
    ExtractTypesUseCase extract,
    ImplementPropertiesUseCase properties,
    ImplementMethodUseCase method,
    CreateServiceUseCase service,
    CompleteGenerationUseCase complete)
{
    public Result<GenerationPlan> Orchestrate(string verb, List<string> args, bool preview, bool verify)
    {
        var planned = verb switch
        {
            "create-classes" => classes.Execute(args, false),
            "extract-types" or "extract-enums" => parse.Execute(args, verb == "extract-enums").Bind(extract),
            "implement" when args.Contains("--method") => method.Execute(args),
            "implement" => properties.Execute(args),
            "create-service" => service.Execute(args),
            _ => new Result<GenerationPlan>.Failure("Unsupported generation request.")
        };

        return planned is Result<GenerationPlan>.Success { Value: var plan }
            ? complete.Execute(plan, preview, verify)
            : planned;
    }
}
