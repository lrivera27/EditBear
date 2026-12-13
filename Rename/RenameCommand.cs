using EditBear.Batch;
using EditBear.FindSymbol;
using Microsoft.CodeAnalysis;

namespace EditBear.Rename;

internal class RenameCommand
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        if (arguments is not (["rename", _, _, _] or ["rename", _, _, "--root", _, _])
            || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: rename Type|Type.Member NewName [--root Directory] --preview|--apply");
            return 1;
        }

        var request = new RenameRequest
        {
            Selector = arguments[1],
            NewName = arguments[2],
            Directory = arguments.Count == 6 ? arguments[4] : ".",
            Preview = arguments[^1] == "--preview",
        };
        var files = new RenameOrchestrator().Orchestrate(request, out var resolution);
        var report = string.Empty;
        if (files.Succeeded && resolution != null)
        {
            var scope = resolution.Interfaces.Count == 0
                ? string.Empty
                : $" Scope includes {string.Join(", ", resolution.Interfaces)} callers.";
            var calls = resolution.Target is IMethodSymbol
                ? resolution.References.Keys.Count(token => CSharpMatches.Classify(token.Parent!) == MatchKind.Call)
                : 0;
            var otherUses = resolution.References.Count - calls;
            var uses = otherUses == 0 ? string.Empty : $", other uses: {otherUses}";
            Console.WriteLine($"Planned declarations: {resolution.Declarations.Count}, call sites: {calls}{uses}.{scope}");

            if (summary != null)
            {
                var target = resolution.Target.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
                var updates = new List<string>();
                if (resolution.Declarations.Count > 1)
                {
                    updates.Add(WriteSummary.Count(resolution.Declarations.Count, "declaration"));
                }

                if (calls > 0)
                {
                    updates.Add(WriteSummary.Count(calls, "call"));
                }

                if (otherUses > 0)
                {
                    updates.Add(WriteSummary.Count(otherUses, calls > 0 ? "other use" : "use"));
                }

                var detail = updates.Count == 0 ? string.Empty : $" ({string.Join(", ", updates)})";
                report = summary.Format(files, $"renamed {target} to {request.NewName}{detail}") ?? string.Empty;
            }
        }

        return BatchCommand.Report(files, Environment.CurrentDirectory, request.Preview, report);
    }
}
