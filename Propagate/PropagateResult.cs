using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropagateResult
{
    public List<string> Names { get; set; } = [];
    public int MappingCount { get; set; }
    public FileEditResult Files { get; set; } = new();

    public static PropagateResult Failure(string error)
    {
        return new PropagateResult { Files = new FileEditResult { Error = error } };
    }
}
