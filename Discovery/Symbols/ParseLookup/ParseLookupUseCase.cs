using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class ParseLookupUseCase(List<string> references) : IUseCase<List<string>, LookupRequest>
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";

    public Result<LookupRequest> Execute(List<string> arguments)
    {
        if (arguments is not ["find" or "references" or "callers", ..])
            return new Result<LookupRequest>.Failure("Expected find, references or callers.");

        var verb = arguments[0];

        // Split the arguments at each --next
        var groups = SplitIntoGroups(arguments);

        // Check the path and the number of selectors in each group
        var error = ValidateGroups(verb, groups);

        if (error != null)
            return new Result<LookupRequest>.Failure(error);

        // Combine the selectors with their shared path and flags
        var request = CreateRequest(arguments, groups);

        // Check qualified selectors and options that require binding
        var selectorError = ValidateSelectors(request);

        if (selectorError != null)
            return new Result<LookupRequest>.Failure(selectorError);

        return new Result<LookupRequest>.Success(request);
    }

    private List<List<string>> SplitIntoGroups(List<string> arguments)
    {
        var groups = new List<List<string>> { new() };
        var tokens = arguments
            .Skip(1)
            .Where(value => value is not (CountFlag or ExcludeTestsFlag));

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

    private string? ValidateGroups(string verb, List<List<string>> groups)
    {
        var first = groups[0];

        if (first.Count is < 1 or > 2 || first.Any(IsOption))
            return Usage(verb);

        foreach (var group in groups.Skip(1))
        {
            if (group.Count == 0 || IsOption(group[0]))
                return "Expected a name after --next.";

            if (group.Count > 1)
                return Usage(verb);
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

    private LookupRequest CreateRequest(List<string> arguments, List<List<string>> groups)
    {
        var first = groups[0];

        return new LookupRequest
        {
            Verb = arguments[0],
            Path = first.Count == 2 ? first[1] : ".",
            Selectors = groups
                .Select(group => group[0])
                .ToList(),
            CountOnly = arguments.Contains(CountFlag),
            ExcludeTests = arguments.Contains(ExcludeTestsFlag)
        };
    }

    private string? ValidateSelectors(LookupRequest request)
    {
        foreach (var selector in request.Selectors)
        {
            if (Regex.IsMatch(selector, @"\A@?[\p{L}_]\w*\z"))
                continue;

            if (request.Verb == "find")
                return "Use a bare name with find, for example find Load. Use references or callers for 'Store.Load(int)'.";

            var error = ValidateQualifiedSelector(selector, request.CountOnly);

            if (error != null)
                return error;
        }

        if (references.Count > 0 && !request.RequiresBinding)
            return "--reference requires a qualified lookup.";

        return null;
    }

    private string? ValidateQualifiedSelector(string selector, bool countOnly)
    {
        if (!Regex.IsMatch(selector, @"^(@?[\p{L}_]\w*\.)+@?[\w*?]+(\([^()]*\))?$"))
            return $"Supply a name or a qualified selector such as Store.Load(int). Invalid selector: {selector}";

        var path = selector.Split('(')[0];
        var member = path.Split('.')[^1];

        if (!countOnly && member.IndexOfAny(['*', '?']) >= 0)
            return "Qualified patterns require --count.";

        return null;
    }
}
