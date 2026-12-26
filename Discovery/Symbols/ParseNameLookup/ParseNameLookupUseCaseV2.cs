using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class ParseNameLookupUseCaseV2 : IUseCase<List<string>, LookupRequest>
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";

    public Result<LookupRequest> Execute(List<string> arguments)
    {
        // These three commands share the same name and optional path syntax
        if (arguments is not ["find" or "references" or "callers", ..])
        {
            return new Result<LookupRequest>.Failure("Expected find, references or callers.");
        }

        var verb = arguments[0];
        var groups = SplitIntoGroups(arguments);
        var error = ValidateGroups(verb, groups);

        // CreateRequest reads the first name from every group, so the whole batch must be valid
        if (error != null)
        {
            return new Result<LookupRequest>.Failure(error);
        }

        var request = CreateRequest(arguments, groups);

        return new Result<LookupRequest>.Success(request);
    }

    private List<List<string>> SplitIntoGroups(List<string> arguments)
    {
        var groups = new List<List<string>> { new() };
        var tokens = arguments.Skip(1).Where(value => value is not (CountFlag or ExcludeTestsFlag));

        foreach (var argument in tokens)
        {
            // Keep empty groups so a trailing or repeated --next reports a missing name
            if (argument == NextFlag)
            {
                groups.Add([]);

                continue;
            }

            groups[^1].Add(argument);
        }

        return groups;
    }

    private string? ValidateGroups(string verb, List<List<string>> groups)
    {
        // Only the first name can be followed by a path. Each additional name uses --next Name
        var first = groups[0];

        if (first.Count is < 1 or > 2 || first.Any(IsOption))
        {
            return Usage(verb);
        }

        foreach (var group in groups.Skip(1))
        {
            // Prefer the missing-name message over generic usage when --next has no name
            if (group.Count == 0 || IsOption(group[0]))
            {
                return "Expected a name after --next.";
            }

            // All names share the path supplied with the first name
            if (group.Count > 1)
            {
                return Usage(verb);
            }
        }

        // Check name syntax last so a malformed group takes precedence
        if (groups.Any(group => !IsBareName(group[0])))
        {
            return $"Use a bare name with {verb}, for example {verb} Load.";
        }

        return null;
    }

    private bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }

    private string Usage(string verb)
    {
        return $"Usage: {verb} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]";
    }

    private bool IsBareName(string name)
    {
        return Regex.IsMatch(name, @"\A@?[\p{L}_]\w*\z");
    }

    private LookupRequest CreateRequest(List<string> arguments, List<List<string>> groups)
    {
        var first = groups[0];

        return new LookupRequest
        {
            Verb = arguments[0],
            Path = first.Count == 2 ? first[1] : ".",
            Selectors = groups.Select(group => group[0]).ToList(),
            CountOnly = arguments.Contains(CountFlag),
            ExcludeTests = arguments.Contains(ExcludeTestsFlag)
        };
    }
}
