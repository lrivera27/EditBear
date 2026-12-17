using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal class FileRemovalPlan
{
    public IReadOnlyList<PlannedSourceEdit> Edits { get; set; } = [];
    public string? Error { get; set; }
}
