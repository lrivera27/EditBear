using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationFactory
{
    public GenerationCommand Create(bool summary, List<string> references, TextWriter output, TextWriter error)
    {
        var writer = new SourceWriter();
        var rules = new GenerationRules();
        var project = new GenerationCompilation(writer, references);
        var report = new ChangeReport();
        var parseArguments = new ParseGenerationArgumentsUseCase();

        var parseCreateClassesArguments = new ParseCreateClassesArgumentsUseCase(rules);
        var createClasses = new CreateClassesUseCase();
        var createClassesOrchestrator = new CreateClassesOrchestrator(parseCreateClassesArguments, createClasses);

        var parseExtraction = new ParseExtractTypesArgumentsUseCase();
        var resolveSources = new ResolveExtractionSourcesUseCase(writer, rules);
        var planExtraction = new PlanExtractionUseCase(rules);
        var extractTypesOrchestrator = new ExtractTypesOrchestrator(parseExtraction, resolveSources, planExtraction);

        var parseProperties = new ParseImplementPropertiesUseCase();
        var readContract = new ReadPropertyContractUseCase(writer);
        var resolveTargets = new ResolvePropertyTargetsUseCase(rules);
        var csharp = new CSharpPropertyRenderer(rules);
        var visualBasic = new VisualBasicPropertyRenderer(rules);
        var generateProperties = new GeneratePropertyImplementationsUseCase(csharp, visualBasic);
        var implementPropertiesOrchestrator = new ImplementPropertiesOrchestrator(
            parseProperties,
            readContract,
            resolveTargets,
            generateProperties);

        var parseMethod = new ParseImplementMethodUseCase();
        var resolveMethod = new ResolveImplementationMethodUseCase(project);
        var planMethod = new PlanMethodImplementationUseCase(rules);
        var checkPlan = new CheckGenerationPlanUseCase();
        var implementMethodOrchestrator = new ImplementMethodOrchestrator(parseMethod, resolveMethod, planMethod, checkPlan);

        var parseService = new ParseCreateServiceArgumentsUseCase(rules);
        var loadProject = new LoadServiceProjectUseCase(project);
        var readRegistrations = new ReadServiceRegistrationsUseCase();
        var resolveService = new ResolveServiceUseCase(rules);
        var planService = new PlanServiceUseCase(rules);
        var createServiceOrchestrator = new CreateServiceOrchestrator(
            parseService,
            loadProject,
            readRegistrations,
            resolveService,
            planService,
            checkPlan);

        var validate = new ValidateGenerationUseCase(writer, rules);
        var verify = new VerifyGenerationUseCase();
        var apply = new ApplyGenerationUseCase(writer);
        var checkGenerationOrchestrator = new CheckGenerationOrchestrator(validate, verify);

        return new GenerationCommand(
            summary,
            output,
            error,
            report,
            parseArguments,
            createClassesOrchestrator,
            extractTypesOrchestrator,
            implementPropertiesOrchestrator,
            implementMethodOrchestrator,
            createServiceOrchestrator,
            checkGenerationOrchestrator,
            apply);
    }
}
