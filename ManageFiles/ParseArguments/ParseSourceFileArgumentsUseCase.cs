namespace EditBear.ManageFiles;

internal class ParseSourceFileArgumentsUseCase
{
    public SourceFileArguments Execute(List<string> arguments)
    {
        var move = arguments is ["move-file", ..];
        if (!HasValidSyntax(arguments))
        {
            var usage = move
                ? "Usage: move-file Source.cs Destination.cs --preview|--apply"
                : "Usage: delete-files Source.cs [Source.vb ...] --preview|--apply";
            return new SourceFileArguments { Error = usage };
        }

        var paths = arguments[1..^1];
        if (!paths.All(IsExplicitPath))
        {
            return new SourceFileArguments { Error = "Supply explicit source file paths without options or wildcards." };
        }

        return new SourceFileArguments
        {
            Sources = move ? paths[..1] : paths,
            Destination = move ? paths[1] : null,
            Preview = arguments[^1] == "--preview",
        };
    }

    private static bool HasValidSyntax(List<string> arguments)
    {
        return arguments is ["move-file", _, _, "--preview" or "--apply"]
            or ["delete-files", _, .., "--preview" or "--apply"];
    }

    private static bool IsExplicitPath(string path)
    {
        return !path.StartsWith("--", StringComparison.Ordinal) && !path.Contains('*') && !path.Contains('?');
    }
}
