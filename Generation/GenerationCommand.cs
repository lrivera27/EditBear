using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    ChangeReport report,
    ParseGenerationArgumentsUseCase parseArguments,
    CreateClassesOrchestrator createClassesOrchestrator,
    ExtractTypesOrchestrator extractTypesOrchestrator,
    ImplementPropertiesOrchestrator implementPropertiesOrchestrator,
    ImplementMethodOrchestrator implementMethodOrchestrator,
    CreateServiceOrchestrator createServiceOrchestrator,
    CompleteGenerationOrchestrator completeGenerationOrchestrator)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            // Resolve the operation and output mode once for planning and reporting
            var parsed = parseArguments.Execute(arguments);

            if (parsed is not Result<GenerationRequest>.Success { Value: var request })
                return ReportFailure(parsed);

            // Plan every change before validating or writing any destination
            var planned = Plan(request);

            if (planned is not Result<GenerationPlan>.Success { Value: var plan })
                return ReportFailure(planned);

            if (request.Mode == GenerationMode.Print)
                return PrintClasses(plan);

            var completion = new CompleteGenerationRequest { Plan = plan, Mode = request.Mode };

            // Validate the batch, then preview, verify or apply it
            var completed = completeGenerationOrchestrator.Orchestrate(completion);

            if (completed is not Result<GenerationPlan>.Success { Value: var result })
                return ReportFailure(completed);

            return Report(request, result, timer.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private Result<GenerationPlan> Plan(GenerationRequest request)
    {
        var arguments = request.Arguments;

        if (request.Verb == "create-classes")
        {
            var classArguments = new CreateClassesArguments { Arguments = arguments, Print = request.Mode == GenerationMode.Print };

            // Build class declarations for printing or file generation
            return createClassesOrchestrator.Orchestrate(classArguments);
        }

        if (request.Verb is "extract-types" or "extract-enums")
        {
            var extraction = new ExtractTypesArguments
            {
                Arguments = arguments,
                Enums = request.Verb == "extract-enums"
            };

            // Split the selected declarations into their own files
            return extractTypesOrchestrator.Orchestrate(extraction);
        }

        return request.Verb switch
        {
            // Insert one interface method into an existing class
            "implement" when request.ImplementMethod => implementMethodOrchestrator.Orchestrate(arguments),
            // Generate C# or VB implementations of a property contract
            "implement" => implementPropertiesOrchestrator.Orchestrate(arguments),
            // Follow an existing registration and plan the service changes together
            "create-service" => createServiceOrchestrator.Orchestrate(arguments),
            _ => throw new UnreachableException()
        };
    }

    private int PrintClasses(GenerationPlan plan)
    {
        var declarations = plan.Changes.Select(change => change.Text);
        var rendered = string
            .Join("\n", declarations)
            .ReplaceLineEndings();
        output.Write(rendered);

        return Success;
    }

    private int Report(GenerationRequest request, GenerationPlan plan, TimeSpan elapsed)
    {
        if (request.Mode == GenerationMode.Verify)
            return ReportProperties(plan);

        var paths = plan.Changes
            .Select(change => Path.GetRelativePath(Environment.CurrentDirectory, change.Path))
            .ToList();
        var lines = FormatPaths(paths, request.Mode);

        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (request.Mode == GenerationMode.Preview)
            return Success;

        if (!summary && plan.ContractPath != null)
            return ReportProperties(plan);

        var message = CompletionMessage(request, plan, elapsed);
        output.WriteLine(message);

        return Success;
    }

    private IEnumerable<string> FormatPaths(List<string> paths, GenerationMode mode)
    {
        if (mode == GenerationMode.ImplicitApply)
        {
            // The legacy enum command lists only the new files
            return paths
                .Skip(1)
                .Select(Path.GetFullPath);
        }

        var preview = mode == GenerationMode.Preview;

        return report.Paths(paths, preview, summary && !preview);
    }

    private int ReportProperties(GenerationPlan plan)
    {
        output.WriteLine($"Exact match for {plan.Changes.Count} files, {plan.PropertyCount} properties, " +
            $"{plan.ConstructorAssignments} constructor assignments. Build and tests not run.");

        return Success;
    }

    private string CompletionMessage(GenerationRequest request, GenerationPlan plan, TimeSpan elapsed)
    {
        var count = plan.Changes.Count;

        if (!summary)
        {
            var unit = count == 1 ? "file" : "files";

            return $"Verified {count} written {unit} against the plan.";
        }

        var action = DescribeAction(request, plan);

        return report.Summary(action, count, elapsed);
    }

    private string DescribeAction(GenerationRequest request, GenerationPlan plan)
    {
        var count = plan.Changes.Count;
        var classes = count == 1 ? "class" : "classes";
        var members = plan.PropertyCount == 1 ? "property" : "properties";

        return request.Verb switch
        {
            "create-classes" => $"created {count} {classes}",
            "create-service" => $"created service {plan.ServiceName}",
            "implement" when request.ImplementMethod => $"implemented {plan.MethodSelector}",
            "implement" => $"created {count} {classes} with {plan.PropertyCount} {members}",
            "extract-types" => DescribeExtraction(plan, "type"),
            "extract-enums" => DescribeExtraction(plan, "enum"),
            _ => throw new UnreachableException()
        };
    }

    private string DescribeExtraction(GenerationPlan plan, string noun)
    {
        var count = plan.Changes.Count(change => change.Original == null) + plan.Reused.Count;

        return count == 1 ? $"extracted 1 {noun}" : $"extracted {count} {noun}s";
    }

    private int ReportFailure<T>(Result<T> outcome) where T : notnull
    {
        if (outcome is not Result<T>.Failure failure)
            throw new UnreachableException();

        error.WriteLine(failure.Error);

        return Failure;
    }
}
