using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropertyMappingPlan
{
    public string Error { get; set; } = string.Empty;
    public bool Succeeded => Error.Length == 0;
    public List<PlannedSourceEdit> Edits { get; set; } = [];
}
