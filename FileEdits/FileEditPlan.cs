namespace EditBear.FileEdits;

internal abstract class FileEditPlan
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> Destinations { get; set; } = [];
    public List<string> ReservedPaths { get; set; } = [];
    public List<string> PreviewPaths { get; set; } = [];
    public string Error { get; set; } = string.Empty;
}
