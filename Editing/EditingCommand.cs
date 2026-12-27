using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Editing;

public class EditingCommand(
    TextWriter output,
    TextWriter error,
    bool includeSummary,
    SourceWriter writer,
    ParseEditingUseCase parse,
    PlanEditingUseCase plan,
    PrepareEditChecksOrchestrator prepareEditChecksOrchestrator,
    Func<CheckEditProjectOrchestrator> createProjectChecks,
    ApplyEditingUseCase apply,
    ChangeReport report,
    EditSummary summary)
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int MinimumSharedPattern = 3;
    private const string MissingMode = "No mode. Preview only. Use --apply to write.";

    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            var input = new ParseEditingRequest { Arguments = arguments };

            // Resolve all files, changes and reporting options
            var parsed = parse.Execute(input);

            if (parsed is not Result<EditingRequest>.Success { Value: var request })
                return ReportParseFailure(parsed);

            if (request.MissingMode)
                error.WriteLine(MissingMode);

            var batch = RunBatch(request);

            if (batch is not Result<EditingResult>.Success { Value: var completed })
                return ReportBatchFailure(request, batch);

            var paths = request.Apply
                ? completed.Writes.ConvertAll(outcome => Relative(outcome.Path))
                : completed.Plan.Changes.ConvertAll(change => Relative(change.Path));

            return Report(request, completed.Plan, paths, timer.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
        finally
        {
            // Previews and rejected plans never reach the writer's commit cleanup
            writer.DiscardReadSnapshots();
        }
    }

    private Result<EditingResult> RunBatch(EditingRequest request)
    {
        // Claim the entire batch before opening the first source, including for previews
        using var planningLocks = new FileLocks();
        var targets = request.Groups.SelectMany(group => group.Paths);
        var busy = planningLocks.ProtectPlanning(targets);

        if (busy != null)
            return new Result<EditingResult>.Failure(busy);

        var planning = new PlanEditingRequest
        {
            Groups = request.Groups,
            Check = request.Check || request.ProjectReferences
        };

        // Plan every group against the preceding edits before writing anything
        var planned = plan.Execute(planning);

        if (planned is not Result<EditingPlan>.Success { Value: var edits })
            return PlanningFailure(request, planned);

        var validation = new CheckEditingRequest
        {
            Formatting = new CheckFormattingRequest { Enabled = request.Format, Changes = edits.Changes },
            Selection = new ResolveEditProjectsRequest
            {
                Changes = edits.Changes,
                CheckedPaths = edits.CheckedPaths,
                ProjectReferences = request.ProjectReferences
            }
        };

        // Check formatting and identify each affected compilation in first-use order
        var prepared = prepareEditChecksOrchestrator.Orchestrate(validation);

        if (prepared is not Result<List<EditProject>>.Success { Value: var projects })
            return CheckFailure(prepared);

        // Share metadata only until this batch has been checked
        var checkEditProjectOrchestrator = createProjectChecks();

        foreach (var project in projects)
        {
            // Finish one project's checks before reading the next project's inputs
            var checkedProject = checkEditProjectOrchestrator.Orchestrate(project);

            if (checkedProject is Result<Unit>.Failure)
                return CheckFailure(checkedProject);
        }

        var result = new EditingResult { Plan = edits };

        if (!request.Apply)
            return new Result<EditingResult>.Success(result);

        // Commit independent files and retain each verification result on failure
        var written = apply.Execute(edits.Changes);

        if (written is not Result<List<WriteOutcome>>.Success { Value: var verified })
        {
            var failure = written.PropagateFailure<List<WriteOutcome>>();
            result.Writes = failure.PartialResult ?? [];

            return new Result<EditingResult>.Failure(failure.Error, result);
        }

        result.Writes = verified;

        return new Result<EditingResult>.Success(result);
    }

    private int ReportParseFailure(Result<EditingRequest> parsed)
    {
        var failure = parsed.PropagateFailure<EditingRequest>();

        if (failure.PartialResult?.MissingMode == true)
            error.WriteLine(MissingMode);

        return ReportFailure(failure.Error);
    }

    private Result<EditingResult> PlanningFailure(EditingRequest request, Result<EditingPlan> planned)
    {
        var failure = planned.PropagateFailure<EditingPlan>();
        var message = request.Groups.Count > 1 ? $"{failure.Error}{Environment.NewLine}No groups applied." : failure.Error;

        return new Result<EditingResult>.Failure(message);
    }

    private Result<EditingResult> CheckFailure<T>(Result<T> result) where T : notnull
    {
        var failure = result.PropagateFailure<Unit>();

        return new Result<EditingResult>.Failure($"{failure.Error} No files written.");
    }

    private int ReportBatchFailure(EditingRequest request, Result<EditingResult> batch)
    {
        var failure = batch.PropagateFailure<EditingResult>();

        foreach (var item in failure.PartialResult?.Writes ?? [])
        {
            var path = Relative(item.Path);
            var status = report.WriteStatus(item);
            var line = Detail(request, path, status);
            output.WriteLine(line);
        }

        return ReportFailure(failure.Error);
    }

    private int ReportFailure(string message)
    {
        error.WriteLine(message);

        return Failure;
    }

    private int Report(EditingRequest request, EditingPlan edits, List<string> paths, TimeSpan elapsed)
    {
        var messages = summary.Messages(request, edits);

        if (request.Format)
            messages.Add("Checked changed XML doc gaps and C# block spacing.");

        var notices = Condense(request, edits.Changes, messages);
        var listing = Paths(request, paths, notices);
        var lines = request.Diff ? Diff(paths, listing, edits.Changes) : listing;

        foreach (var line in notices.Concat(lines))
        {
            output.WriteLine(line);
        }

        if (!request.Apply)
            return request.MissingMode ? Failure : Success;

        if (!includeSummary && !request.Details)
        {
            var plural = paths.Count == 1 ? "" : "s";
            output.WriteLine($"Verified {paths.Count} written file{plural} against the plan.");
        }

        if (includeSummary)
        {
            var action = summary.Describe(request, edits);
            var receipt = report.Summary(action, paths.Count, elapsed);
            output.WriteLine(receipt);
        }

        return Success;
    }

    private IEnumerable<string> Diff(List<string> paths, List<string> listing, List<SourceChange> changes)
    {
        var headings = changes
            .Select((change, index) => change.Original == change.Text ? $"No net change {paths[index]}" : listing[index])
            .ToList();

        return report.WithDiff(headings, changes);
    }

    private string Relative(string path) => Path.GetRelativePath(Environment.CurrentDirectory, path);

    private List<string> Condense(EditingRequest request, List<SourceChange> changes, List<string> messages)
    {
        if (request.Details || messages.Count != changes.Count || changes.Count < MinimumSharedPattern)
            return messages;

        var patterns = messages
            .Select((m, i) => m.StartsWith(changes[i].Path + " matched ") ? m[changes[i].Path.Length..] : "")
            .Distinct()
            .ToList();

        return patterns.Count == 1 && patterns[0] != "" ? ["Each file" + patterns[0]] : messages;
    }

    private List<string> Paths(EditingRequest request, List<string> paths, List<string> messages)
    {
        if (request.Details)
            return Details(request, paths);

        if (!request.Compact)
            return SummaryPaths(request, paths);

        return PreviewPaths(request, paths, messages);
    }

    private List<string> SummaryPaths(EditingRequest request, List<string> paths)
    {
        var combined = report.Paths(paths, !request.Apply, includeSummary && request.Apply);

        if (!includeSummary || !request.Apply || request.Groups.Count == 1 || request.Groups.Sum(g => g.Paths.Count) != paths.Count)
            return combined;

        var separate = new List<string>();
        var offset = 0;

        foreach (var group in request.Groups)
        {
            var selected = paths.GetRange(offset, group.Paths.Count);
            var lines = report.Paths(selected, false, true);
            separate.AddRange(lines);
            offset += selected.Count;
        }

        return separate.Sum(l => l.Length) < combined.Sum(l => l.Length) ? separate : combined;
    }

    private List<string> PreviewPaths(EditingRequest request, List<string> paths, List<string> messages)
    {
        var operations = request.Groups.SelectMany(g => g.Operations);
        var perFileCounts = operations.Any(operation =>
        {
            var countsVary = operation.Counts.Count > 1 || operation.MethodCounts.Count > 1;
            var groupedPattern = operation.Pattern && request.Groups.Count > 1;

            return countsVary || operation.Option == "--replace-total" || groupedPattern;
        });
        var repeatedFiles = request.Groups.Sum(group => group.Paths.Count) > paths.Count;
        var distinctMatches = messages.Any(message => message.Contains(" matched ") && !message.StartsWith("Each file "));

        if (perFileCounts || repeatedFiles || distinctMatches)
            return report.Paths(paths, true, false);

        var result = new List<string>();

        foreach (var group in request.Groups)
        {
            var selected = group.Paths
                .Select(Relative)
                .ToList();
            var lines = report.Paths(selected, true, true);

            if (lines.Count == selected.Count && !lines.Any(l => l.StartsWith("  ")))
                return report.Paths(paths, true, false);

            if (request.Groups.Count > 1)
                lines[0] = $"Group {request.Groups.IndexOf(group) + 1}. " + lines[0];

            result.AddRange(lines);
        }

        result.Add($"Previewed {paths.Count} files.");

        return result;
    }

    private List<string> Details(EditingRequest request, List<string> paths)
    {
        var status = request.Apply ? "Verified" : "Would change";

        return paths
            .Select(path => Detail(request, path, status))
            .ToList();
    }

    private string Detail(EditingRequest request, string path, string status)
    {
        var groups = request.Groups
            .Where(g => g.Paths.Any(p => Relative(p).Equals(path, SourcePaths.Comparison)))
            .ToList();
        var total = groups.Sum(g => g.Operations.Count);
        var numbers = groups.Select(g => request.Groups.IndexOf(g) + 1);
        var operation = total == 1 ? "change" : "changes";
        var origin = groups.Count == 1 ? "group" : "groups";

        return $"{status} {path} ({total} {operation} from {origin} {string.Join(", ", numbers)})";
    }
}
