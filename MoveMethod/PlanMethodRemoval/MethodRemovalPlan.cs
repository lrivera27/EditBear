using EditBear.FileEdits;

namespace EditBear.MoveMethod;

internal class MethodRemovalPlan
{
    public PlannedSourceEdit Edit { get; set; } = new();
    public string Declaration { get; set; } = string.Empty;
}
