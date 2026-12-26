using System.Text.RegularExpressions;

namespace EditBear.Discovery;

public class ParseDefinitionsArgumentsUseCase : IUseCase<List<string>, DefinitionsRequest>
{
    private const string CountFlag = "--count";
    private const string ExcludeTestsFlag = "--exclude-tests";
    private const string NextFlag = "--next";
    public const string Usage = "Usage: definitions Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]";

    public Result<DefinitionsRequest> Execute(List<string> command)
    {
        // Separate the shared flags from the positional arguments
        var arguments = command
            .Skip(1)
            .ToList();
        var countOnly = arguments.Remove(CountFlag);
        var excludeTests = arguments.Remove(ExcludeTestsFlag);

        if (arguments.LastOrDefault() == NextFlag)
        {
            return new Result<DefinitionsRequest>.Failure("Add a selector after --next, for example --next Save.");
        }

        // Read the first name, optional path and any additional names
        var request = ReadNamesAndPath(arguments, countOnly, excludeTests);

        if (request == null)
        {
            return new Result<DefinitionsRequest>.Failure(Usage);
        }

        // Require a bare name for each definition
        var nameError = ValidateNames(request.Names);

        if (nameError != null)
        {
            return new Result<DefinitionsRequest>.Failure(nameError);
        }

        // Check that the search path is a directory or source file
        var pathError = ValidatePath(request.Path);

        if (pathError != null)
        {
            return new Result<DefinitionsRequest>.Failure(pathError);
        }

        return new Result<DefinitionsRequest>.Success(request);
    }

    private DefinitionsRequest? ReadNamesAndPath(List<string> arguments, bool countOnly, bool excludeTests)
    {
        if (arguments.Count == 0 || arguments[0] == NextFlag)
        {
            return null;
        }

        var request = new DefinitionsRequest
        {
            Names = [arguments[0]],
            CountOnly = countOnly,
            ExcludeTests = excludeTests
        };
        var index = 1;

        if (arguments.Count > 1 && arguments[1] != NextFlag)
        {
            request.Path = arguments[1];
            index++;
        }

        while (index < arguments.Count)
        {
            if (arguments[index++] != NextFlag || index >= arguments.Count)
            {
                return null;
            }

            request.Names.Add(arguments[index++]);
        }

        return request;
    }

    private string? ValidateNames(List<string> names)
    {
        foreach (var name in names)
        {
            if (!Regex.IsMatch(name, @"\A[\p{L}_]\w*\z"))
            {
                return "Use a bare name with definitions, for example definitions Load. " +
                    "Use references or callers for 'Store.Load(int)'.";
            }
        }

        return null;
    }

    private string? ValidatePath(string path)
    {
        var extension = Path
            .GetExtension(path)
            .ToLowerInvariant();
        var sourceFile = extension is ".cs" or ".vb" && File.Exists(path);

        if (!sourceFile && !Directory.Exists(path))
        {
            return $"Choose an existing directory or .cs or .vb file. Received '{path}'.";
        }

        return null;
    }
}
