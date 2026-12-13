using EditBear.Batch;

namespace EditBear.ImplementInterface;

internal class ExtractInterfaceCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments is not [_, var source, var contract, "--preview" or "--apply"]
            || Path.GetFileName(contract) != contract || !contract.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Usage: extract-interface Model.cs IModel.cs --preview|--apply (new file beside the class)");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var name = Path.GetFileNameWithoutExtension(contract);
        var result = new ExtractInterfaceOrchestrator().Orchestrate(source, name, preview);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview);
    }
}
