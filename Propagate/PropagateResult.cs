using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropagateResult
{
    public string PropertyName { get; set; } = string.Empty;
    public FileEditResult Files { get; set; } = new();

    public static PropagateResult Failure(string error)
    {
        return new PropagateResult { Files = new FileEditResult { Error = error } };
    }
}
