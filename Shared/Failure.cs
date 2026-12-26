namespace EditBear;

public abstract partial class Result<T>
{
    public sealed class Failure : Result<T>
    {
        public string Error { get; }

        public string? PartialOutput { get; }

        public Failure(string error, string? partialOutput = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(error);
            Error = error;
            PartialOutput = partialOutput;
        }

        public override Result<TNext> Bind<TNext>(IUseCase<T, TNext> next)
        {
            return new Result<TNext>.Failure(Error, PartialOutput);
        }
    }
}
