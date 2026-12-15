using EditBear.FileEdits;
using EditBear.ManageFiles;
using EditBear.Reporting;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.MoveType;

internal class MoveTypeCommand(MoveTypeUseCase move)
{
    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        if (references.Count != 0
            || arguments is not [_, var source, var destination, "--namespace", var target, "--projects", _, _, .., "--preview" or "--apply"]
            || arguments[1..3].Concat(arguments[6..^1]).Any(IsPattern)
            || !source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !destination.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || target.Split('.').Any(part => !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None))
        {
            Console.Error.WriteLine("Usage: move-type From.cs To.cs --namespace New.Name --projects A.csproj B.csproj [...] --preview|--apply");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var result = move.Execute(source, destination, target, arguments[6..^1], preview);
        var report = summary?.Format(result, "moved 1 class");
        return FileEditReport.Print(result, Environment.CurrentDirectory, preview, report,
            "Verified changed files and source removal.");
    }

    public static MoveTypeCommand Create()
    {
        var removal = new PlanFileRemovalUseCase();
        var apply = ApplyFileEditsUseCase.Create();
        var move = new MoveTypeUseCase(removal, apply);
        return new MoveTypeCommand(move);
    }

    private static bool IsPattern(string path)
    {
        return path.StartsWith("--", StringComparison.Ordinal) || path.IndexOfAny(['*', '?', '$', '%', ';', '@', ':']) >= 0
            || Path.IsPathRooted(path);
    }
}
