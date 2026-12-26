using EditBear.Writing;

namespace EditBear.Generation;

public class CreateClassesUseCase(GenerationRules rules)
{
    private const string Usage = "Usage: create-classes Directory Namespace Name [options] --preview|--apply";

    public Result<GenerationPlan> Execute(List<string> args, bool print)
    {
        var plan = new GenerationPlan();

        try
        {
            var error = Plan(args, plan, print);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> args, GenerationPlan plan, bool print)
    {
        if (print)
        {
            return PlanGroup(args, plan, true);
        }

        var start = 0;
        while (start <= args.Count)
        {
            var next = args.IndexOf("--next", start);
            var end = next < 0 ? args.Count : next;
            var group = args[start..end];
            var error = PlanGroup(group, plan, false);
            if (error != null)
            {
                return error;
            }

            start = end + 1;
        }

        var count = plan.Changes.Count;
        plan.Action = count == 1 ? "created 1 class" : $"created {count} classes";
        return null;
    }

    private string? PlanGroup(List<string> args, GenerationPlan plan, bool print)
    {
        if (!print && (args.Count < 3 || args.Take(2).Any(x => string.IsNullOrWhiteSpace(x) || x.StartsWith("--"))))
        {
            return Usage;
        }

        var names = print ? args : args[2..];
        var options = names.Where(x => x.StartsWith("--")).ToList();
        names = names.Where(x => !x.StartsWith("--")).ToList();
        var access = options.Where(x => x is "--public" or "--internal").ToList();
        var kind = options.Where(x => x is "--plain" or "--sealed" or "--abstract" or "--static").ToList();
        if (options.Count != access.Count + kind.Count)
        {
            return "Unknown class option.";
        }

        if (names.Count == 0 || access.Count > 1 || kind.Count > 1)
        {
            return Usage;
        }

        if (names.Any(name => !rules.ClassName(name)))
        {
            return "Invalid class name.";
        }

        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            return "Multiple class names refer to the same file.";
        }

        if (!print && !rules.NamespaceName(args[1]))
        {
            return "Invalid namespace.";
        }

        var directory = print ? "." : args[0];
        directory = NormalizeDevicePath(directory);

        var components = directory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (components.Any(x => x is not "." and not ".." && (x.EndsWith('.') || x.EndsWith(' '))))
        {
            return "Use paths without trailing dots or spaces.";
        }

        var header = print ? "" : $"namespace {args[1]};\n\n";
        var visibility = access.FirstOrDefault() == "--internal" ? "internal" : "public";
        var modifier = kind.FirstOrDefault() is null or "--plain" ? "" : kind[0][2..] + " ";
        foreach (var name in names)
        {
            var path = Path.Combine(directory, name + ".cs");
            var text = $"{header}{visibility} {modifier}class {name}\n{{\n}}\n";
            plan.Changes.Add(new SourceChange { Path = path, Text = text });
        }

        return null;
    }

    private string NormalizeDevicePath(string path)
    {
        if (path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\") || path.StartsWith(@"\??\"))
        {
            return path[4..];
        }

        return path;
    }
}
