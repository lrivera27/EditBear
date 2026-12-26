using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class ParseNameLookupUseCaseV2 : IUseCase<List<string>, LookupRequest>
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";

    // Parses find, references or callers arguments into a name lookup request
    public Result<LookupRequest> Execute(List<string> arguments)
    {
        if (arguments is not ["find" or "references" or "callers", ..])
        {
            return new Result<LookupRequest>.Failure("Expected find, references or callers.");
        }

        var verb = arguments[0];
        var groups = SplitIntoGroups(arguments);
        var error = ValidateGroups(verb, groups);

        if (error != null)
        {
            return new Result<LookupRequest>.Failure(error);
        }

        var request = CreateRequest(arguments, groups);

        return new Result<LookupRequest>.Success(request);
    }

    // Splits arguments at --next and keeps empty groups for validation
    private List<List<string>> SplitIntoGroups(List<string> arguments)
    {
        var groups = new List<List<string>> { new() };
        var tokens = arguments.Skip(1).Where(value => value is not (CountFlag or ExcludeTestsFlag));

        foreach (var argument in tokens)
        {
            if (argument == NextFlag)
            {
                groups.Add([]);

                continue;
            }

            groups[^1].Add(argument);
        }

        return groups;
    }

    // Checks group structure and names, returning the first error or null
    private string? ValidateGroups(string verb, List<List<string>> groups)
    {
        var first = groups[0];

        if (first.Count is < 1 or > 2 || first.Any(IsOption))
        {
            return Usage(verb);
        }

        foreach (var group in groups.Skip(1))
        {
            if (group.Count == 0 || IsOption(group[0]))
            {
                return "Expected a name after --next.";
            }

            if (group.Count > 1)
            {
                return Usage(verb);
            }
        }

        if (groups.Any(group => !IsBareName(group[0])))
        {
            return $"Use a bare name with {verb}, for example {verb} Load.";
        }

        return null;
    }

    // Checks whether an argument starts with --
    private bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }

    // Builds the usage message for the requested command
    private string Usage(string verb)
    {
        return $"Usage: {verb} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]";
    }

    // Checks for a single identifier such as Load or @class
    private bool IsBareName(string name)
    {
        return Regex.IsMatch(name, @"\A@?[\p{L}_]\w*\z");
    }

    // Combines the names in order with their shared path and flags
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
