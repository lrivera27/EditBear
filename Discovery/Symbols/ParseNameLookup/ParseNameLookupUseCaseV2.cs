using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class ParseNameLookupUseCaseV2 : IUseCase<List<string>, LookupRequest>
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";

    public Result<LookupRequest> Execute(List<string> arguments)
    {
        if (arguments is not ["find" or "references" or "callers", ..])
        {
            return new Result<LookupRequest>.Failure("Expected find, references or callers.");
        }

        var verb = arguments[0];
        var operands = arguments.Skip(1)
            .Where(value => value is not (CountFlag or ExcludeTestsFlag))
            .ToList();

        if (operands.Count == 0 || IsOption(operands[0]))
        {
            return Usage(verb);
        }

        var hasPath = operands.Count > 1 && !IsOption(operands[1]);
        var path = hasPath ? operands[1] : ".";
        var names = new List<string> { operands[0] };

        // Only the first name can be followed by a path. Each additional name uses --next Name
        var remaining = operands.Skip(hasPath ? 2 : 1);

        foreach (var pair in remaining.Chunk(2))
        {
            if (pair[0] != NextFlag)
            {
                return Usage(verb);
            }

            if (pair is not [_, var name] || IsOption(name))
            {
                return new Result<LookupRequest>.Failure("Expected a name after --next.");
            }

            names.Add(name);
        }

        if (!names.All(IsBareName))
        {
            return new Result<LookupRequest>.Failure(
                $"Use a bare name with {verb}, for example {verb} Load.");
        }

        var request = new LookupRequest
        {
            Verb = verb,
            Path = path,
            Selectors = names,
            CountOnly = arguments.Contains(CountFlag),
            ExcludeTests = arguments.Contains(ExcludeTestsFlag)
        };

        return new Result<LookupRequest>.Success(request);
    }

    private bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }

    private bool IsBareName(string name)
    {
        return Regex.IsMatch(name, @"\A@?[\p{L}_]\w*\z");
    }

    private Result<LookupRequest>.Failure Usage(string verb)
    {
        return new Result<LookupRequest>.Failure(
            $"Usage: {verb} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]");
    }
}
