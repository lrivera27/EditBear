namespace EditBear;

public interface IUseCase<in TRequest, TResponse> where TResponse : notnull
{
    Result<TResponse> Execute(TRequest request);
}
