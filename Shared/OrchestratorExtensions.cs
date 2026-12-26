using System.Diagnostics;

namespace EditBear;

public static class OrchestratorExtensions
{
    public static Result<TResponse> Orchestrate<TRequest, TResponse>(
        this IOrchestrator<TRequest, TResponse> orchestrator,
        Result<TRequest> input)
        where TRequest : notnull
        where TResponse : notnull
    {
        return input switch
        {
            Result<TRequest>.Success success => orchestrator.Orchestrate(success.Value),
            Result<TRequest>.Failure failure => new Result<TResponse>.Failure(failure.Error, failure.PartialOutput),
            _ => throw new UnreachableException()
        };
    }
}
