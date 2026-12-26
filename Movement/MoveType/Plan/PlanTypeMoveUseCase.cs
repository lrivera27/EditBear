namespace EditBear.Movement;

public class PlanTypeMoveUseCase : IUseCase<PlanTypeMoveRequest, PlanTypeMoveResult>
{
    public Result<PlanTypeMoveResult> Execute(PlanTypeMoveRequest request)
    {
        // Redirect project dependencies in the original project order
        var builders = UpdateReferences(request);

        // Keep source changes before project files and the removal last
        var sources = request.Sources.Values
            .SelectMany(group => group)
            .ToList();
        var sourceChanges = sources.Select(source => source.Change);
        var projectChanges = builders.Select(builder => builder.ProjectChange());
        var changes = sourceChanges
            .Concat(projectChanges)
            .OfType<Writing.SourceChange>()
            .ToList();
        var plan = new MovementPlan { Changes = changes, Removals = [request.Removal] };

        // Preserve the expected bindings at each source's final path
        var bindings = sources.ToDictionary(source => source.Tree.FilePath, source => source.ExpectedBindings, SourcePaths.Comparer);
        var projects = builders
            .Select(builder => builder.Build())
            .ToList();
        var result = new PlanTypeMoveResult { Projects = projects, ExpectedBindings = bindings, Plan = plan };

        return new Result<PlanTypeMoveResult>.Success(result);
    }

    private List<MovementProjectBuilder> UpdateReferences(PlanTypeMoveRequest request)
    {
        var builders = request.Sources.Keys.ToDictionary(project => project, project => new MovementProjectBuilder(project));
        var destination = builders[request.Destination];

        foreach (var entry in request.Sources)
        {
            var builder = builders[entry.Key];
            var remaining = entry.Value
                .Where(source => !source.Moving)
                .ToList();
            var moved = entry.Value.SingleOrDefault(source => source.Moving);

            if (moved != null)
            {
                var dependencies = request.Sources.Keys.Where(project => moved.Dependencies.Contains(project.Name));
                destination.Include(moved, dependencies);
            }

            builder.Keep(remaining);

            if (!remaining.Any(source => source.UsesTarget))
                continue;

            builder.Add(request.Destination);

            if (!remaining.Any(source => source.Dependencies.Contains(request.Origin.Name)))
                builder.Remove(request.Origin);
        }

        return builders.Values.ToList();
    }
}
