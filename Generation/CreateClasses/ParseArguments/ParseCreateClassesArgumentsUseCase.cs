namespace EditBear.Generation;

public class ParseCreateClassesArgumentsUseCase(GenerationRules rules) : IUseCase<CreateClassesArguments, List<CreateClassesRequest>>
{
    private const string Usage = "Usage: create-classes Directory Namespace Name [options] --preview|--apply";
    private const string Next = "--next";

    public Result<List<CreateClassesRequest>> Execute(CreateClassesArguments input)
    {
        // Printed declarations form one group without a directory or namespace
        var print = input.Print;
        var groups = SplitGroups(input.Arguments, print);
        var requests = new List<CreateClassesRequest>();

        // Build one request per group and stop at the first error
        foreach (var group in groups)
        {
            var parsed = ParseGroup(group, print);

            if (parsed is not Result<CreateClassesRequest>.Success { Value: var request })
                return parsed.PropagateFailure<List<CreateClassesRequest>>();

            requests.Add(request);
        }

        return new Result<List<CreateClassesRequest>>.Success(requests);
    }

    private IEnumerable<List<string>> SplitGroups(List<string> arguments, bool print)
    {
        if (print)
        {
            yield return arguments;

            yield break;
        }

        var start = 0;
        var next = arguments.IndexOf(Next);

        while (next >= 0)
        {
            yield return arguments[start..next];

            start = next + 1;
            next = arguments.IndexOf(Next, start);
        }

        yield return arguments[start..];
    }

    private Result<CreateClassesRequest> ParseGroup(List<string> arguments, bool print)
    {
        if (!print && !HasDestination(arguments))
            return new Result<CreateClassesRequest>.Failure(Usage);

        var tokens = print ? arguments : arguments[2..];
        var options = tokens
            .Where(token => token.StartsWith("--"))
            .ToList();
        var names = tokens
            .Where(token => !token.StartsWith("--"))
            .ToList();
        var access = options
            .Where(option => option is "--public" or "--internal")
            .ToList();
        var kind = options
            .Where(option => option is "--plain" or "--sealed" or "--abstract" or "--static")
            .ToList();

        if (options.Count != access.Count + kind.Count)
            return new Result<CreateClassesRequest>.Failure("Unknown class option.");

        var conflictingOptions = access.Count > 1 || kind.Count > 1;

        if (names.Count == 0 || conflictingOptions)
            return new Result<CreateClassesRequest>.Failure(Usage);

        if (names.Any(name => !rules.ClassName(name)))
            return new Result<CreateClassesRequest>.Failure("Invalid class name.");

        var distinctNames = names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        if (distinctNames != names.Count)
            return new Result<CreateClassesRequest>.Failure("Multiple class names refer to the same file.");

        if (!print && !rules.NamespaceName(arguments[1]))
            return new Result<CreateClassesRequest>.Failure("Invalid namespace.");

        var directory = print ? "." : NormalizeDevicePath(arguments[0]);
        var components = directory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (components.Any(HasInvalidSuffix))
            return new Result<CreateClassesRequest>.Failure("Use paths without trailing dots or spaces.");

        var request = new CreateClassesRequest
        {
            Directory = directory,
            Namespace = print ? null : arguments[1],
            Names = names,
            Visibility = access.FirstOrDefault() == "--internal" ? "internal" : "public",
            Modifier = kind.FirstOrDefault() is null or "--plain" ? null : kind[0][2..]
        };

        return new Result<CreateClassesRequest>.Success(request);
    }

    private bool HasDestination(List<string> arguments)
    {
        if (arguments.Count < 3)
            return false;

        return arguments
            .Take(2)
            .All(value => !string.IsNullOrWhiteSpace(value) && !value.StartsWith("--"));
    }

    private bool HasInvalidSuffix(string component)
    {
        if (component is "." or "..")
            return false;

        return component.EndsWith('.') || component.EndsWith(' ');
    }

    private string NormalizeDevicePath(string path)
    {
        if (path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\") || path.StartsWith(@"\??\"))
            return path[4..];

        return path;
    }
}
