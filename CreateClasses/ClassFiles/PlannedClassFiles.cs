using EditBear.FileEdits;

namespace EditBear.CreateClasses;

internal class PlannedClassFiles : FileEditPlan
{
    public string DirectoryPath { get; set; } = string.Empty;
    public Dictionary<string, string> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
