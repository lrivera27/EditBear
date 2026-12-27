namespace EditBear;

public interface ICombinedRequest<TFirst, TSecond, TRequest>
{
    public static abstract TRequest From(TFirst first, TSecond second);
}
