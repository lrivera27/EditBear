using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class ImplementationResult
{
    public FileEditResult Files { get; set; } = new();
    public int VerifiedFiles { get; private set; }
    public int Properties { get; private set; }
    public int Assignments { get; private set; }

    public void RecordVerification(ImplementationPlan plan)
    {
        VerifiedFiles = plan.Sources.Count;
        Properties = plan.PropertiesPerClass * VerifiedFiles;
        Assignments = plan.HasConstructor ? Properties : 0;
    }
}
