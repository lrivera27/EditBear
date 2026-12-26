using System.Text.RegularExpressions;

namespace EditBear.Discovery;

public class PrepareDefinitionsUseCase : IUseCase<DefinitionsRequest, PrepareDefinitionsResult>
{
    public Result<PrepareDefinitionsResult> Execute(DefinitionsRequest request)
    {
        if (request.Names.Count == 0)
        {
            return new Result<PrepareDefinitionsResult>.Failure("Expected at least one declaration name.");
        }

        // Scan each spelling once and keep repeated names for reporting
        var names = request.Names
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Reject qualified selectors before accessing the search path
        if (names.Any(name => !Regex.IsMatch(name, @"\A[\p{L}_]\w*\z")))
        {
            return new Result<PrepareDefinitionsResult>.Failure(
                "Use a bare name with definitions, for example definitions Load. " +
                "Use references or callers for 'Store.Load(int)'.");
        }

        var query = new PrepareDefinitionsResult { Request = request, DistinctNames = names };

        return new Result<PrepareDefinitionsResult>.Success(query);
    }
}
