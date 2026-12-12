using EditBear.Batch;

namespace EditBear.ImplementInterface;

internal class ImplementInterfaceCommand
{
    public int Run(IReadOnlyList<string> arguments)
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
            Console.Error.WriteLine("Usage: implement IModel.cs Model.cs [Other.vb ...] [--constructor] --preview|--apply [--verify]|--verify");
            return 1;
        }

        var request = new ImplementInterfaceRequest
        {
            ContractPath = arguments[1],
            OutputPaths = outputs,
            Constructor = constructor,
            Apply = flags.Contains("--apply"),
            Verify = flags.Contains("--verify"),
        };
        var result = new BatchOrchestrator().Orchestrate(request);
        var status = BatchCommand.Report(result.Files, Directory.GetCurrentDirectory(), flags[0] == "--preview");
        if (result.VerifiedFiles > 0)
        {
            Console.WriteLine($"Exact match for {result.VerifiedFiles} files, {result.Properties} properties, {result.Assignments} constructor assignments. Build and tests not run.");
        }

        return status;
    }
}
