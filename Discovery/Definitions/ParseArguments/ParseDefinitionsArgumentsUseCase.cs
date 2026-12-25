using System.Text.RegularExpressions;

namespace EditBear.Discovery;

public class ParseDefinitionsArgumentsUseCase
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";
    public const string Usage = "Usage: definitions Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]";

    public ParseDefinitionsArgumentsResult Execute(List<string> command)
    {
        var arguments = command.Skip(1).ToList();
        var countOnly = arguments.Remove(CountFlag);
        var excludeTests = arguments.Remove(ExcludeTestsFlag);
        var request = new DefinitionsRequest
        {
            CountOnly = countOnly,
            ExcludeTests = excludeTests
        };

        if (arguments.LastOrDefault() == NextFlag)
        {
            return new ParseDefinitionsArgumentsResult { Error = "Add a selector after --next, for example --next Save." };
        }

        if (arguments.Count == 0 || arguments[0] == NextFlag)
        {
            return new ParseDefinitionsArgumentsResult { Error = Usage };
        }

        request.Names.Add(arguments[0]);
        var index = 1;
        if (arguments.Count > 1 && arguments[1] != NextFlag)
        {
            request.Path = arguments[1];
            index++;
        }

        while (index < arguments.Count)
        {
            if (arguments[index++] != NextFlag)
            {
                return new ParseDefinitionsArgumentsResult { Error = Usage };
            }

            request.Names.Add(arguments[index++]);
        }

        foreach (var name in request.Names)
        {
            if (!Regex.IsMatch(name, @"\A[\p{L}_]\w*\z"))
            {
                return new ParseDefinitionsArgumentsResult
                {
                    Error = "Use a bare name with definitions, for example definitions Load. " +
                        "Use references or callers for 'Store.Load(int)'.",
                };
            }
        }

        var extension = Path.GetExtension(request.Path).ToLowerInvariant();
        var sourceFile = extension is ".cs" or ".vb" && File.Exists(request.Path);
        if (!sourceFile && !Directory.Exists(request.Path))
        {
            return new ParseDefinitionsArgumentsResult
            {
                Error = $"Choose an existing directory or .cs or .vb file. Received '{request.Path}'."
            };
        }

        return new ParseDefinitionsArgumentsResult { Request = request };
    }
}
