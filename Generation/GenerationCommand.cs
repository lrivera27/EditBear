using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Generation;

public class GenerationCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    SourceWriter writer,
    GenerationRules rules,
    ChangeReport report,
    CreateClassesUseCase classes,
    ParseExtractTypesArgumentsUseCase parseExtractTypesArguments,
    ExtractTypesUseCase extract,
    ImplementPropertiesUseCase properties,
    ImplementMethodUseCase method,
    CreateServiceUseCase service)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            return Dispatch(arguments, timer);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or BadImageFormatException or System.Xml.XmlException or NotSupportedException)
        {
            return Fail(exception.Message);
        }
    }

    private int Dispatch(List<string> arguments, Stopwatch timer)
    {
        var plan = new GenerationPlan();
        var verb = arguments.FirstOrDefault();
        if (verb is not ("create-classes" or "extract-types" or "extract-enums" or "implement" or "create-service"))
        {
            var invalid = classes.Execute(arguments, plan, true);
            if (invalid != null)
            {
                return Fail(invalid);
            }

            var declarations = plan.Changes.Select(x => x.Text);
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

        var failure = verb switch
        {
            "create-classes" => classes.Execute(args, plan, false),
            "extract-types" or "extract-enums" => ExtractTypes(args, plan, verb == "extract-enums"),
            "implement" when args.Contains("--method") => method.Execute(args, plan),
            "implement" => properties.Execute(args, plan),
            "create-service" => service.Execute(args, plan),
            _ => "Unsupported generation request."
        };
        if (failure != null)
        {
            return Fail(failure);
        }

        var conflict = rules.ValidatePaths(plan, verify);
        if (conflict != null)
        {
            return Fail(conflict);
        }

        if (verify)
        {
            return Verify(plan);
        }

        foreach (var existing in plan.Reused)
        {
            var changed = plan.Changes.Any(change => Path.GetFullPath(change.Path).Equals(existing.Key, StringComparison.OrdinalIgnoreCase));
            if (changed || writer.Read(existing.Key) != existing.Value)
            {
                return Fail($"Conflicting extraction: {existing.Key}");
            }
        }

        var preview = mode == "--preview";
        var writeError = preview ? null : writer.Apply(plan.Changes);
        if (writeError != null)
        {
            return Fail(writeError);
        }

        if (!preview && plan.ContractPath != null && writer.Read(plan.ContractPath) != plan.OriginalContract)
        {
            return Fail("Interface changed while writing.");
        }

        WriteReport(plan, preview, implicitApply, timer.Elapsed);
        return 0;
    }

    private string? ExtractTypes(List<string> args, GenerationPlan plan, bool enums)
    {
        var parsed = parseExtractTypesArguments.Execute(args, enums);
        if (parsed.Request == null)
        {
            return parsed.Error ?? ParseExtractTypesArgumentsUseCase.MissingSources;
        }

        return extract.Execute(parsed.Request, plan);
    }

    private int Verify(GenerationPlan plan)
    {
        foreach (var change in plan.Changes)
        {
            var expected = System.Text.Encoding.UTF8.GetBytes(change.Text);
            var bytes = File.ReadAllBytes(change.Path);
            if (!bytes.AsSpan().SequenceEqual(expected))
            {
                return Fail($"{change.Path} differs from expected output.");
            }
        }

        output.WriteLine(plan.Report);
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
