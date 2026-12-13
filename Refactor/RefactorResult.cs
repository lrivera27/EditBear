using EditBear.FileEdits;

namespace EditBear.Refactor;

internal class RefactorResult
{
    public FileEditResult Files { get; set; } = new();
    public List<RefactorOutcome> Outcomes { get; } = [];
}
