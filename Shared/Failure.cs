namespace EditBear;

public abstract partial class Result<T>
{
    public sealed class Failure : Result<T>
    {
        public string Error { get; }

        public T? PartialResult { get; }
        public bool HasPartialResult { get; }

        public Failure(string error)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(error);
            Error = error;
        }

        public Failure(string error, T partialResult) : this(error)
        {
            ArgumentNullException.ThrowIfNull(partialResult);
            PartialResult = partialResult;
            HasPartialResult = true;
        }

        public override Result<TNext> Bind<TNext>(IUseCase<T, TNext> next)
        {
            return Propagate<TNext>();
        }

        internal Result<TNext>.Failure Propagate<TNext>() where TNext : notnull
        {
            // Partial data belongs to the operation that produced it
            if (this is Result<TNext>.Failure sameType)
            {
                return sameType;
            }

            return new Result<TNext>.Failure(Error);
        }
    }
}
