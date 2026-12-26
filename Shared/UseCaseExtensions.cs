namespace EditBear;

public static class UseCaseExtensions
{
    public static Result<TResponse> Execute<TRequest, TResponse>(
        this IUseCase<TRequest, TResponse> useCase,
        Result<TRequest> input)
        where TRequest : notnull
        where TResponse : notnull
    {
        return input.Bind(useCase);
    }
}
