namespace EditBear;

public abstract partial class Result<T>
{
    public sealed class Success : Result<T>
    {
        public T Value { get; }

        public Success(T value)
        {
            ArgumentNullException.ThrowIfNull(value);
            Value = value;
        }

        public override Result<TNext> Bind<TNext>(IUseCase<T, TNext> next)
        {
            return next.Execute(Value);
        }
    }
}
