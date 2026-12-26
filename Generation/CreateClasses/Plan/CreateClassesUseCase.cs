using EditBear.Writing;

namespace EditBear.Generation;

public class CreateClassesUseCase : IUseCase<List<CreateClassesRequest>, GenerationPlan>
{
    public Result<GenerationPlan> Execute(List<CreateClassesRequest> requests)
    {
        // Produce a single ordered batch so conflicts are checked before any write
        var changes = requests
            .SelectMany(GenerateDeclarations)
            .ToList();
        var plan = new GenerationPlan { Changes = changes };

        return new Result<GenerationPlan>.Success(plan);
    }

    private IEnumerable<SourceChange> GenerateDeclarations(CreateClassesRequest request)
    {
        var header = request.Namespace == null ? string.Empty : $"namespace {request.Namespace};\n\n";
        var modifier = request.Modifier == null ? string.Empty : request.Modifier + " ";

        foreach (var name in request.Names)
        {
            var path = Path.Combine(request.Directory, name + ".cs");
            var text = $"{header}{request.Visibility} {modifier}class {name}\n{{\n}}\n";

            yield return new SourceChange { Path = path, Text = text };
        }
    }
}
