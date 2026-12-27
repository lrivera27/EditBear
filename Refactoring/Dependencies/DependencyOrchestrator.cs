namespace EditBear.Refactoring;

public class DependencyOrchestrator(
    ParseDependencyUseCase parse,
    ResolveDependencyTargetsUseCase resolveTargets,
    ResolveDependencyUseCase resolve,
    PlanDependencyConstructorsUseCase planConstructors,
    PlanDependencyCallsUseCase planCalls,
    PlanDependencyUseCase planDependency,
    ReadTestUsageUseCase readUsage,
    ReadDependencyContextUseCase readContext,
    PrepareDependencyReportUseCase prepareReport,
    DescribeDependencyTestsUseCase describeTests,
    GenerateFixtureUseCase generateFixture,
    CompleteDependencyUseCase complete) : IOrchestrator<RefactoringStepRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Orchestrate(RefactoringStepRequest request)
    {
        // Separate forwarding and shared dependency options
        var parsed = parse.Execute(request);

        if (parsed is not Result<ParseDependencyResult>.Success { Value: var options })
            return parsed.PropagateFailure<RefactoringStepResult>();

        // Select each eligible class once in argument order
        var targets = resolveTargets.Execute(options.Selection);

        // Resolve the parameter type or reserve a new source beside the first class
        var dependency = resolve.Execute(targets, options);

        // Plan every constructor before looking for calls
        var constructors = planConstructors.Execute(dependency, options);

        // Forward the argument or introduce one shared local per factory block
        var calls = planCalls.Execute(constructors, options);

        // Combine all edits and translate sampled factory locations
        var plan = planDependency.Execute(constructors, calls);

        if (plan is not Result<PlanDependencyResult>.Success { })
            return plan.PropagateFailure<RefactoringStepResult>();

        // Locate the selected test invocations in the original project
        var usage = readUsage.Execute(options.Usage);

        if (usage is not Result<DescribeDependencyTestsRequest>.Success { })
            return usage.PropagateFailure<RefactoringStepResult>();

        // Collect the requested examples from the original sources
        var context = readContext.Execute(targets, options);

        // Render the planned source excerpts followed by the original callers and counts
        var description = prepareReport.Execute(plan, context);

        if (description is not Result<PrepareDependencyReportResult>.Success { })
            return description.PropagateFailure<RefactoringStepResult>();

        if (options.Fixture is not { } fixtureOptions)
        {
            // Show existing test examples and helper source
            var examples = describeTests.Execute(usage);

            // Combine the source changes and their requested examples
            return complete.Execute(description, examples);
        }

        // Generate a fixture beside the single matching helper
        var fixture = generateFixture.Execute(usage, fixtureOptions);

        // Show the generated fixture alongside the selected examples
        var tests = describeTests.Execute(usage, fixture);

        // Check both planned destinations and include the generated source
        return complete.Execute(description, tests);
    }
}
