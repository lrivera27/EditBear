using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropertyMappingPlan
{
    public string ProjectionError { get; set; } = string.Empty;
    public List<PlannedSourceEdit> Edits { get; set; } = [];
}
