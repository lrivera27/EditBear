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

        // Require a bare declaration name for every selector
        if (request.Names.Any(name => !Regex.IsMatch(name, @"\A[\p{L}_]\w*\z")))
        {
            return new Result<PrepareDefinitionsResult>.Failure(
                "Use a bare name with definitions, for example definitions Load. " +
                "Use references or callers for 'Store.Load(int)'.");
        }

        // Keep only the names and the requested level of detail
        var query = new PrepareDefinitionsResult { Names = request.Names, CountOnly = request.CountOnly };

        return new Result<PrepareDefinitionsResult>.Success(query);
    }
}
