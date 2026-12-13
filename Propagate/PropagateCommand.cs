using EditBear.Batch;

namespace EditBear.Propagate;

internal class PropagateCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments is not [_, var property, var model, var dto, "--map", _, .., "--preview" or "--apply"])
        {
            Console.Error.WriteLine("Usage: propagate 'string Title' Model.cs Dto.cs --map Mapping.cs [More.cs ...] --preview|--apply");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var plans = new PlanPropagationUseCase().Execute(property, model, dto, arguments[5..^1]);
        var result = new BatchOrchestrator().Orchestrate(plans, preview);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview);
    }
}
