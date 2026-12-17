using EditBear.EditSource;
using EditBear.Reporting;

namespace EditBear.Refactor;

internal static class AddDependencyCommand
{
    public static string Describe(AddDependencyRequest request, int calls)
    {
        var usage = calls == 0 ? string.Empty : $" and updated {WriteSummary.Count(calls, "call")}";
        return $"added {request.Dependency} to {request.Target}{usage}";
    }

    public static string Describe(SharedDependencyRequest request, int calls)
    {
        var action = request.Create ? "created and wired" : "wired";
        var count = WriteSummary.Count(calls, "call");
        var message = $"{action} {request.Dependency} into {count}";
        return request.FixtureName.Length > 0 ? $"{message} and created {request.FixtureName}" : message;
    }

    private static SharedDependencyRequest? ParseShared(List<string> arguments, int shared)
    {
        var options = arguments[(shared + 2)..];
        var request = new SharedDependencyRequest
        {
            Targets = arguments[1..shared],
            Dependency = arguments[shared + 1],
        };
        var usage = options.IndexOf("--test-usage");
        if (usage >= 0)
        {
            var inputs = options[(usage + 1)..];
            options = options[..usage];
            if (!options.Contains("--context") || !ParseTestOptions(request, inputs))
            {
                return null;
            }
        }

        if (options.Any(option => option is not ("--create" or "--context"))
            || options.Distinct().Count() != options.Count
            || request.Targets.Any(target => target.StartsWith("--", StringComparison.Ordinal)))
        {
            return null;
        }

        request.Create = options.Contains("--create");
        request.ShowContext = options.Contains("--context");
        return request;
    }

    private static bool ParseTestOptions(SharedDependencyRequest request, List<string> inputs)
    {
        if (inputs is [.., "--fixture", var name, var key])
        {
            if (string.IsNullOrWhiteSpace(name) || name.StartsWith("--", StringComparison.Ordinal)
                || key.Length == 0 || char.IsAsciiDigit(key[0])
                || key.Any(character => character != '_' && !char.IsAsciiLetterOrDigit(character)))
            {
                return false;
            }

            request.FixtureName = name;
            request.EnvironmentKey = key;
            inputs = inputs[..^3];
        }

        request.TestInputs = inputs;
        return ValidTestInputs(inputs);
    }

    private static bool ValidTestInputs(List<string> inputs)
    {
        if (inputs.Count is < 1 or > 2 || inputs.Distinct().Count() != inputs.Count)
        {
            return false;
        }

        return inputs.All(input => !string.IsNullOrWhiteSpace(input)
            && !input.StartsWith("--", StringComparison.Ordinal) && !input.Any(char.IsControl));
    }

    public static IRefactorStep? Parse(List<string> arguments)
    {
        var shared = arguments.IndexOf("--shared");
        if (shared >= 2 && shared + 1 < arguments.Count)
        {
            return ParseShared(arguments, shared);
        }

        int? position = null;
        string? parameterDoc = null;
        while (arguments.Count > 5)
        {
            if (position == null && arguments is [.., "--position", var number] && SourceChange.ParseCount(number) is int ordinal)
            {
                position = ordinal;
            }
            else if (parameterDoc == null && arguments is [.., "--param-doc", var text])
            {
                parameterDoc = text;
            }
            else
            {
                return null;
            }

            arguments = arguments[..^2];
        }

        if (arguments is not [_, var target, var dependency, "--argument", var argument])
        {
            return null;
        }

        return new AddDependencyRequest
        {
            Target = target,
            Dependency = dependency,
            Argument = argument,
            Position = position,
            ParameterDoc = parameterDoc,
        };
    }
}
