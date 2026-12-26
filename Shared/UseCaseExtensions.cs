using System.Diagnostics;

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

    public static Result<TResponse> Execute<TRequest, TResponse, TFirst, TSecond>(
        this IUseCase<TRequest, TResponse> useCase,
        Result<TFirst> first,
        Result<TSecond> second)
        where TRequest : ICombinedRequest<TFirst, TSecond, TRequest>
        where TResponse : notnull
        where TFirst : notnull
        where TSecond : notnull
    {
        if (first is Result<TFirst>.Failure firstFailure)
        {
            return firstFailure.Propagate<TResponse>();
        }

        if (second is Result<TSecond>.Failure secondFailure)
        {
            return secondFailure.Propagate<TResponse>();
        }

        if (first is Result<TFirst>.Success left && second is Result<TSecond>.Success right)
        {
            var request = TRequest.From(left.Value, right.Value);

            return useCase.Execute(request);
        }

        throw new UnreachableException();
    }

    public static Result<TResponse> Execute<TRequest, TResponse, TFirst, TSecond>(
        this IUseCase<TRequest, TResponse> useCase,
        Result<TFirst> first,
        TSecond second)
        where TRequest : ICombinedRequest<TFirst, TSecond, TRequest>
        where TResponse : notnull
        where TFirst : notnull
        where TSecond : notnull
    {
        if (first is Result<TFirst>.Failure failure)
        {
            return failure.Propagate<TResponse>();
        }

        if (first is Result<TFirst>.Success success)
        {
            var request = TRequest.From(success.Value, second);

            return useCase.Execute(request);
        }

        throw new UnreachableException();
    }
}
