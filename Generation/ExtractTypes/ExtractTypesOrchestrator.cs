namespace EditBear.Generation;

public class ExtractTypesOrchestrator(
    ParseExtractTypesArgumentsUseCase parseArguments,
    ResolveExtractionSourcesUseCase resolveSources,
    PlanExtractionUseCase planExtraction) : IOrchestrator<ExtractTypesArguments, GenerationPlan>
{
    public Result<GenerationPlan> Orchestrate(ExtractTypesArguments request)
    {
        // Group names by source or select all eligible types
        var sources = parseArguments.Execute(request);

        // Resolve declarations and check existing destinations in source order
        var selections = resolveSources.Execute(sources);

        // Rewrite each source and prepare its extracted files
        return planExtraction.Execute(selections);
    }
}
