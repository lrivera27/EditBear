using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationFactory
{
    public GenerationCommand Create(bool summary, List<string> references, TextWriter output, TextWriter error)
    {
        var writer = new SourceWriter();
        var rules = new GenerationRules();
        var report = new ChangeReport();
        var classes = new CreateClassesUseCase(rules);
        var parseExtractTypesArguments = new ParseExtractTypesArgumentsUseCase();
        var extract = new ExtractTypesUseCase(writer, rules);
        var project = new GenerationCompilation(writer, references);
        var method = new ImplementMethodUseCase(project, rules);
        var builder = new ImplementationBuilder(rules);
        var properties = new ImplementPropertiesUseCase(writer, rules, builder);
        var reader = new RegistrationReader();
        var services = new ServiceBuilder(rules);
        var service = new CreateServiceUseCase(project, rules, reader, services);
        var complete = new CompleteGenerationUseCase(writer, rules);
        var generationOrchestrator = new GenerationOrchestrator(
            classes, parseExtractTypesArguments, extract, properties, method, service, complete);

        return new GenerationCommand(summary, output, error, report, classes, generationOrchestrator);
    }
}
