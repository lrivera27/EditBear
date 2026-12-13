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

        var request = new PropagateRequest
        {
            Property = property,
            Model = model,
            Dto = dto,
            Mappings = arguments[5..^1],
            Preview = arguments[^1] == "--preview",
        };
        var result = new PropagateOrchestrator().Orchestrate(request);
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), request.Preview);
    }
}
