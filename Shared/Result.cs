namespace EditBear;

public abstract partial class Result<T> : IResult<T> where T : notnull
{
    private Result()
    {
    }

    public static Result<T> FromValidation(T value, string? error)
    {
        return error == null ? new Success(value) : new Failure(error);
    }

    public abstract Result<TNext> Bind<TNext>(IUseCase<T, TNext> next) where TNext : notnull;

    internal Result<TNext>.Failure PropagateFailure<TNext>() where TNext : notnull
    {
        if (this is Failure failure)
        {
            return failure.Propagate<TNext>();
        }

        throw new InvalidOperationException("Cannot propagate a successful result as a failure.");
    }
}
