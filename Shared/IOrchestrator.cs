namespace EditBear;

public interface IOrchestrator<in TRequest, TResponse> where TResponse : notnull
{
    Result<TResponse> Orchestrate(TRequest request);
}
