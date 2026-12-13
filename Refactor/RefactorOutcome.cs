using EditBear.ChangeSignature;
using EditBear.EditSource;

namespace EditBear.Refactor;

internal class RefactorOutcome
{
    public IRefactorStep Step { get; }
    public SignaturePlan Plan { get; set; } = new();
    public List<EditSourceRequest> Edits { get; set; } = [];
    public string Name { get; set; } = string.Empty;
    public int OtherUses { get; set; }

    public RefactorOutcome(IRefactorStep step)
    {
        Step = step;
    }
}
