using EditBear.Batch;

namespace EditBear.AddDependency;

internal class AddDependencyCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments.Count is not (6 or 8) || arguments[3] != "--argument"
            || arguments.Count == 8 && arguments[5] != "--root" || arguments[^1] is not ("--apply" or "--preview"))
        {
            Console.Error.WriteLine("Usage: add-dependency Service IClock --argument clock [--root Directory] --preview|--apply");
            return 1;
        }

        var request = new AddDependencyRequest
        {
            Target = arguments[1],
            Dependency = arguments[2],
            Argument = arguments[4],
            Directory = arguments.Count == 8 ? arguments[6] : ".",
        };
        var preview = arguments[^1] == "--preview";
        var plans = new PlanAddDependencyUseCase().Execute(request, out var calls);
        var files = new BatchOrchestrator().Orchestrate(plans, preview);
        if (files.Succeeded)
        {
            Console.WriteLine($"Planned constructors: 1, call sites: {calls}.");
        }

        return BatchCommand.Report(files, Environment.CurrentDirectory, preview);
    }
}
