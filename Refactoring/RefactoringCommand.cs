using System.Diagnostics;
using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringCommand(
    TextWriter output,
    TextWriter error,
    bool includeSummary,
    ParseRefactoringArgumentsUseCase parseArguments,
    LoadRefactoringUseCase load,
    ResolveRefactoringScopeUseCase resolveScope,
    ReadRestoredReferencesUseCase readRestored,
    CompileRenameProjectsUseCase compileProjects,
    EditRefactoringOrchestrator editRefactoringOrchestrator,
    MemberOrchestrator memberOrchestrator,
    DependencyOrchestrator dependencyOrchestrator,
    PropagateOrchestrator propagateOrchestrator,
    AddUsingOrchestrator addUsingOrchestrator,
    ExtractInterfaceOrchestrator extractInterfaceOrchestrator,
    AdvanceRefactoringOrchestrator advanceRefactoringOrchestrator,
    CheckRefactoringOrchestrator checkRefactoringOrchestrator,
    ApplyRefactoringUseCase applyRefactoring,
    ChangeReport report)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            // Select the source root and one final mode for all steps
            var parsed = parseArguments.Execute(arguments);

            if (parsed is not Result<ParseRefactoringArgumentsResult>.Success { Value: var request })
                return ReportFailure(parsed);

            // Resolve the scope and compiler inputs before planning any writes
            var loaded = LoadProjects(request);

            if (loaded is not Result<List<RefactoringProject>>.Success { Value: var configurations })
                return ReportPlanningFailure(loaded);

            var planned = PlanConfigurations(configurations, request);

            if (planned is not Result<RefactoringPlan>.Success { Value: var plan })
                return ReportPlanningFailure(planned);

            if (!request.Apply)
                return Preview(request.Root, plan.Messages, plan.Changes);

            // Write each changed file once and verify its planned bytes
            var written = applyRefactoring.Execute(plan.Changes);

            if (written is Result<List<WriteOutcome>>.Failure failure)
                return ReportWriteFailure(request.Root, failure);

            return Report(request.Root, plan.Messages, plan.Summary, plan.Changes, timer.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private Result<List<RefactoringProject>> LoadProjects(ParseRefactoringArgumentsResult request)
    {
        // Read one immutable source snapshot for the complete operation
        var loaded = load.Execute(request.Root);

        if (loaded is not Result<LoadRefactoringResult>.Success { Value: var sources })
            return loaded.PropagateFailure<List<RefactoringProject>>();

        var scope = new ResolveRefactoringScopeRequest { Sources = sources, Steps = request.Steps };

        // Identify project boundaries for enum renames with callers in other assemblies
        var resolved = resolveScope.Execute(scope);

        if (resolved is not Result<List<RenameProject>>.Success { Value: var projects })
            return resolved.PropagateFailure<List<RefactoringProject>>();

        if (projects.Count == 0)
            return new Result<List<RefactoringProject>>.Success([sources.Project]);

        var libraries = new Dictionary<string, ProjectLibraries>(SourcePaths.Comparer);

        var callersFirst = projects
            .AsEnumerable()
            .Reverse();

        foreach (var project in callersFirst)
        {
            if (libraries.ContainsKey(project.Path))
                continue;

            var input = new ReadRestoredReferencesRequest { Project = project.Path, Required = project.RequiresPackages };

            // Verify the local restore before accepting each project's package references
            var restored = readRestored.Execute(input);

            if (restored is not Result<ProjectLibraries>.Success { Value: var references })
            {
                var failure = restored.PropagateFailure<List<RefactoringProject>>();

                return new Result<List<RefactoringProject>>.Failure($"{project.Path}: {failure.Error}");
            }

            libraries.Add(project.Path, references);

            foreach (var dependency in references.RestoredProjects)
            {
                libraries.TryAdd(dependency.Key, dependency.Value);
            }
        }

        var compilation = new CompileRenameProjectsRequest
        {
            Source = sources.Project,
            Projects = projects,
            Libraries = libraries
        };

        // Bind project sources in dependency order
        return compileProjects.Execute(compilation);
    }

    private Result<RefactoringPlan> PlanConfigurations(
        List<RefactoringProject> configurations,
        ParseRefactoringArgumentsResult request)
    {
        RefactoringPlan? first = null;

        foreach (var project in configurations)
        {
            var planned = PlanOperations(project, request, first?.Changes);

            if (planned is not Result<RefactoringPlan>.Success { Value: var plan })
                return planned;

            first ??= plan;
        }

        if (first == null)
            return new Result<RefactoringPlan>.Failure("No project configuration to check.");

        return new Result<RefactoringPlan>.Success(first);
    }

    private Result<RefactoringPlan> PlanOperations(
        RefactoringProject original,
        ParseRefactoringArgumentsResult request,
        List<SourceChange>? expected)
    {
        var project = original;
        var messages = new List<string>();
        var summary = new List<string>();
        var formatPaths = new HashSet<string>(SourcePaths.Comparer);

        foreach (var operation in request.Steps)
        {
            var input = new RefactoringStepRequest
            {
                Project = project,
                Arguments = operation,
                Apply = request.Apply
            };

            // Resolve each operation against the preceding step's project
            var planned = PlanStep(input);

            if (planned is not Result<RefactoringStepResult>.Success { Value: var step })
                return planned.PropagateFailure<RefactoringPlan>();

            var advance = new AdvanceRefactoringRequest { Project = project, Step = step };

            // Check updated bindings before advancing to the next step
            var advanced = advanceRefactoringOrchestrator.Orchestrate(advance);

            if (advanced is not Result<RefactoringProject>.Success { Value: var next })
                return advanced.PropagateFailure<RefactoringPlan>();

            project = next;
            messages.AddRange(step.Messages);
            summary.AddRange(step.Summary);
            formatPaths.UnionWith(step.FormatPaths);
        }

        var validation = new CheckRefactoringRequest
        {
            Original = original.Compilations,
            Project = project,
            Expected = expected,
            FormatPaths = formatPaths
        };

        // Check the combined replacements before touching the filesystem
        var checkedPlan = checkRefactoringOrchestrator.Orchestrate(validation);

        if (checkedPlan is not Result<CheckRefactoringResult>.Success { Value: var plan })
            return checkedPlan.PropagateFailure<RefactoringPlan>();

        var result = new RefactoringPlan { Messages = messages, Summary = summary, Changes = plan.Changes };

        return new Result<RefactoringPlan>.Success(result);
    }

    private Result<RefactoringStepResult> PlanStep(RefactoringStepRequest request)
    {
        return request.Arguments switch
        {
            [] => new Result<RefactoringStepResult>.Failure("Invalid refactoring step."),
            ["edit", ..] => Edit(request),
            // Resolve declarations, signatures and call sites together
            ["rename" or "change-signature" or "change-calls", ..] => memberOrchestrator.Orchestrate(request),
            // Wire constructors and their callers
            ["add-dependency" or "inject", ..] => dependencyOrchestrator.Orchestrate(request),
            // Add properties to both models and their projections
            ["propagate", ..] => propagateOrchestrator.Orchestrate(request),
            // Resolve a missing type against the current diagnostics
            ["add-using", ..] => addUsingOrchestrator.Orchestrate(request),
            // Add an interface and update its implementing class
            ["extract-interface", ..] => extractInterfaceOrchestrator.Orchestrate(request),
            _ => new Result<RefactoringStepResult>.Failure("Invalid refactoring operation.")
        };
    }

    private Result<RefactoringStepResult> Edit(RefactoringStepRequest request)
    {
        var mode = request.Apply ? "--apply" : "--preview";
        var input = new ParseEditingRequest
        {
            Arguments = [.. request.Arguments, mode],
            Root = request.Project.Root,
            PlannedPaths = request.Project.Files
                .Where(file => file.Original == null)
                .Select(file => file.Path)
                .ToList()
        };
        var edit = new EditRefactoringRequest { Input = input, Sources = request.Project.Files };

        // Use the standalone edit planner with the latest in-memory sources
        return editRefactoringOrchestrator.Orchestrate(edit);
    }

    private int ReportPlanningFailure<T>(Result<T> result) where T : notnull
    {
        if (result is not Result<T>.Failure failure)
            throw new UnreachableException();

        var message = failure.Error;
        var usage = message.StartsWith("Invalid refactoring.") || message.StartsWith("Could not find C# member");
        error.WriteLine(usage ? message : $"{message} No files written.");

        return Failure;
    }

    private int ReportWriteFailure(string root, Result<List<WriteOutcome>>.Failure failure)
    {
        var details = report.WriteDetails(root, failure.PartialResult);

        foreach (var line in details)
        {
            output.WriteLine(line);
        }

        return ReportFailure(failure);
    }

    private int ReportFailure<T>(Result<T> result) where T : notnull
    {
        if (result is not Result<T>.Failure failure)
            throw new UnreachableException();

        error.WriteLine(failure.Error);

        return Failure;
    }

    private int Preview(string root, List<string> messages, List<SourceChange> changes)
    {
        WriteDetails(root, messages, changes, preview: true);

        return Success;
    }

    private int Report(
        string root,
        List<string> messages,
        List<string> summary,
        List<SourceChange> changes,
        TimeSpan duration)
    {
        WriteDetails(root, messages, changes, preview: false);

        if (!includeSummary)
        {
            var files = changes.Count == 1 ? "file" : "files";
            output.WriteLine($"Verified {changes.Count} written {files} against the plan.");

            return Success;
        }

        var action = string.Join(", then ", summary);
        var receipt = report.Summary(action, changes.Count, duration);
        output.WriteLine(receipt);

        return Success;
    }

    private void WriteDetails(string root, List<string> messages, List<SourceChange> changes, bool preview)
    {
        var compact = includeSummary && !preview;

        foreach (var message in messages)
        {
            if (compact && message.StartsWith("Planned "))
                continue;

            output.WriteLine(message);
        }

        var paths = changes
            .Select(change => Path.GetRelativePath(root, change.Path))
            .ToList();
        var listing = report.Paths(paths, preview, compact);

        foreach (var line in listing)
        {
            output.WriteLine(line);
        }
    }
}
