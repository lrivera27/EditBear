using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class ImplementationResult
{
    public FileEditResult Files { get; set; } = new();
    public int VerifiedFiles { get; set; }
    public int Properties { get; set; }
    public int Assignments { get; set; }
}
