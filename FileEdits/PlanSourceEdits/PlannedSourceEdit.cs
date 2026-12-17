using System.Text;

namespace EditBear.FileEdits;

internal class PlannedSourceEdit : FileEditPlan
{
    public byte[]? DestinationBytes { get; set; }
    public bool RemoveSource { get; set; }
    public bool CreateDestinationsOnly { get; set; }
    public string DestinationDirectory { get; set; } = string.Empty;
    public byte[] OriginalBytes { get; set; } = [];
    public Encoding Encoding { get; set; } = Encoding.UTF8;
    public SourceEditContent Content { get; set; } = new();
}
