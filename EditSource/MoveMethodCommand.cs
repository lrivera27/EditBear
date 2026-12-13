using EditBear.Batch;

namespace EditBear.EditSource;

internal class MoveMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments is not [_, var source, var selector, var destination, "--preview" or "--apply"]
            || !source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !destination.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Usage: move-method Source.cs Method Destination.cs --preview|--apply");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var result = new MoveMethodOrchestrator().Orchestrate(source, selector, destination, preview);
        return BatchCommand.Report(result, Environment.CurrentDirectory, preview);
    }
}
