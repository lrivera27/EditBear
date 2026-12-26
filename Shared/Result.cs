namespace EditBear;

public abstract partial class Result<T> : IResult<T> where T : notnull
{
    private Result()
    {
    }

    public abstract Result<TNext> Bind<TNext>(IUseCase<T, TNext> next) where TNext : notnull;
}
