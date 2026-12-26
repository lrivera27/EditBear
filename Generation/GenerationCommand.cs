using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    ChangeReport report,
    CreateClassesUseCase classes,
    GenerationOrchestrator generationOrchestrator)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            return Dispatch(arguments, timer);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Dispatch(List<string> arguments, Stopwatch timer)
    {
        var verb = arguments.FirstOrDefault();
        if (verb is not ("create-classes" or "extract-types" or "extract-enums" or "implement" or "create-service"))
        {
            var printed = classes.Execute(arguments, true);

            if (printed is not Result<GenerationPlan>.Success { Value: var generated })
            {
                return Fail(((Result<GenerationPlan>.Failure)printed).Error);
            }

            var declarations = generated.Changes.Select(x => x.Text);
            var rendered = string.Join("\n", declarations).ReplaceLineEndings();
            output.Write(rendered);
            return 0;
        }

        var args = arguments[1..];
        if (verb == "implement" && args is [.., "--apply", "--verify"])
        {
            args.RemoveAt(args.Count - 1);
        }

        var mode = args.LastOrDefault();
        var implicitApply = verb == "extract-enums" && mode is not ("--preview" or "--apply")
            && args.Count(x => x.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) == 1;
        var verify = mode == "--verify" && verb == "implement" && !args.Contains("--method");
        if (!implicitApply && !verify && mode is not ("--preview" or "--apply"))
        {
            return Fail($"Usage: {verb} ... --preview|--apply");
        }

        if (!implicitApply)
        {
            args.RemoveAt(args.Count - 1);
        }

        if (args.Any(x => x is "--preview" or "--apply" or "--verify"))
        {
            return Fail("Usage: specify just one mode.");
        }

        var preview = mode == "--preview";
        var result = generationOrchestrator.Orchestrate(verb, args, preview, verify);

        if (result is not Result<GenerationPlan>.Success { Value: var plan })
        {
            return Fail(((Result<GenerationPlan>.Failure)result).Error);
        }

        if (verify)
        {
            output.WriteLine(plan.Report);

            return 0;
        }

        WriteReport(plan, preview, implicitApply, timer.Elapsed);

        return 0;
    }

    private void WriteReport(GenerationPlan plan, bool preview, bool implicitApply, TimeSpan elapsed)
    {
        var paths = plan.Changes.Select(x => Path.GetRelativePath(Environment.CurrentDirectory, x.Path)).ToList();
        var lines = implicitApply ? paths.Skip(1).Select(Path.GetFullPath) : report.Paths(paths, preview, summary && !preview);
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (preview)
        {
            return;
        }

        if (plan.Report != null && !summary)
        {
            output.WriteLine(plan.Report);
            return;
        }

        var unit = paths.Count == 1 ? "file" : "files";
        var message = summary ? report.Summary(plan.Action, paths.Count, elapsed)
            : $"Verified {paths.Count} written {unit} against the plan.";
        output.WriteLine(message);
    }

    private int Fail(string message)
    {
        error.WriteLine(message);
        return 1;
    }
}
