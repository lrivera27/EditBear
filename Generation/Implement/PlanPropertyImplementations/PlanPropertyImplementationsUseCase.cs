using EditBear.Writing;

namespace EditBear.Generation;

public class PlanPropertyImplementationsUseCase(GenerationRules rules, ImplementationBuilder builder)
    : IUseCase<PlanPropertyImplementationsRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(PlanPropertyImplementationsRequest request)
    {
        // Read-only properties require a constructor in every implementation
        var contract = request.Contract;
        var constructor = request.Constructor || contract.Properties.Any(property => !property.Writable);

        // Reserve the contract and property names before checking output names
        var names = contract.Properties
            .Select(property => property.Name)
            .Append(contract.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = new List<SourceChange>();

        // Generate each class in argument order and stop at the first invalid destination
        foreach (var path in request.Outputs)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path
                .GetExtension(path)
                .ToLowerInvariant();
            var validName = rules.ClassName(name) && names.Add(name);
            var validDestination = extension is ".cs" or ".vb" && !path.StartsWith("--");

            if (!validName || !validDestination)
                return new Result<GenerationPlan>.Failure($"Invalid implementation destination: {path}");

            var text = builder.Build(contract, name, constructor, extension == ".vb");
            changes.Add(new SourceChange { Path = path, Text = text });
        }

        // Count generated properties across all outputs and preserve the source snapshot
        var count = contract.Properties.Count * changes.Count;
        var plan = new GenerationPlan
        {
            Changes = changes,
            PropertyCount = count,
            ConstructorAssignments = constructor ? count : 0,
            ContractPath = request.ContractPath,
            OriginalContract = contract.Source
        };

        return new Result<GenerationPlan>.Success(plan);
    }
}
