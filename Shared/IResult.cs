namespace EditBear;

public interface IResult<T> where T : notnull
{
    Result<TNext> Bind<TNext>(IUseCase<T, TNext> next) where TNext : notnull;
}
