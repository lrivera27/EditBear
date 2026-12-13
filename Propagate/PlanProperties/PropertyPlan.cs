using EditBear.FileEdits;

namespace EditBear.Propagate;

internal class PropertyPlan
{
    public string Name { get; set; } = string.Empty;
    public PlannedSourceEdit Model { get; set; } = new();
    public PlannedSourceEdit Dto { get; set; } = new();
}
