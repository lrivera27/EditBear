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

    public static AddDependencyRequest? Parse(List<string> arguments)
    {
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
