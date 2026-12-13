using EditBear.FileEdits;

namespace EditBear.ChangeSignature;

internal class SignaturePlan
{
    public List<PlannedSourceEdit> Files { get; set; } = [];
    public int Declarations { get; set; }
    public int Calls { get; set; }
    public string Error { get; set; } = string.Empty;
}
