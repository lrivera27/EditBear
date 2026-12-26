namespace EditBear.Discovery;

public class ReportDefinitionsUseCase(TextWriter output, DefinitionLocationFormatter formatter)
    : IUseCase<DefinitionsResult, Unit>
{
    public Result<Unit> Execute(DefinitionsResult result)
    {
        // Report each selector in the original order, including repeated names
        foreach (var name in result.Query.Names)
        {
            var matches = result.Matches[name];

            // Show locations unless the caller requested counts alone
            var lines = result.Query.CountOnly ? [] : formatter.FormatLocations(matches.Locations);

            foreach (var line in lines)
            {
                output.WriteLine(line);
            }

            // Only completed scans reach this step
            output.WriteLine($"{name} name candidates: {matches.Count}");
        }

        return new Result<Unit>.Success(Unit.Value);
    }
}
