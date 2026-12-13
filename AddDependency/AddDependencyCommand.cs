using EditBear.Batch;

namespace EditBear.AddDependency;

internal static class AddDependencyCommand
{
    public static string Describe(AddDependencyRequest request, int calls)
    {
        var usage = calls == 0 ? string.Empty : $" and updated {WriteSummary.Count(calls, "call")}";
        return $"added {request.Dependency} to {request.Target}{usage}";
    }

    public static AddDependencyRequest? Parse(List<string> arguments)
    {
        if (arguments is not [_, var target, var dependency, "--argument", var argument])
        {
            return null;
        }

        return new AddDependencyRequest { Target = target, Dependency = dependency, Argument = argument };
    }
}
