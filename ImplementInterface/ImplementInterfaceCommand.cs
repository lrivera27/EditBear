using EditBear.Reporting;

namespace EditBear.ImplementInterface;

internal class ImplementInterfaceCommand
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        var outputs = arguments.Skip(2).TakeWhile(arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToList();
        var flags = arguments.Skip(2 + outputs.Count).ToList();
        var constructor = flags.Count > 0 && flags[0] == "--constructor";
        if (constructor)
        {
            flags.RemoveAt(0);
        }

        if (outputs.Count == 0 || flags is not (["--preview"] or ["--apply"] or ["--verify"] or ["--apply", "--verify"]))
        {
            Console.Error.WriteLine("Usage: implement IModel.cs Model.cs [Other.vb ...] [--constructor] --preview|--apply|--verify");
            return 1;
        }

        var request = new ImplementInterfaceRequest
        {
            ContractPath = arguments[1],
            OutputPaths = outputs,
            Constructor = constructor,
            Apply = flags.Contains("--apply"),
            Preview = flags.Contains("--preview"),
        };
        var result = new ImplementInterfaceOrchestrator().Orchestrate(request);
        var verification = $"Exact match for {result.VerifiedFiles} files, {result.Properties} properties, {result.Assignments} constructor assignments. Build and tests not run.";
        var report = (string?)null;
        if (request.Apply && summary != null)
        {
            var classes = WriteSummary.Count(result.VerifiedFiles, "class", "classes");
            var properties = WriteSummary.Count(result.Properties, "property", "properties");
            report = summary.Format(result.Files, $"created {classes} with {properties}");
        }

        return FileEditReport.Print(result.Files, Directory.GetCurrentDirectory(), request.Preview, report, verification);
    }
}
