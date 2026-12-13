using EditBear.EditSource;
using EditBear.FindSymbol;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;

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

    public void RecordRename(SymbolResolution resolution)
    {
        Name = resolution.Target.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
        Plan.Declarations = resolution.Declarations.Count;
        Plan.InterfaceName = string.Join(", ", resolution.Interfaces);
        if (resolution.Target is IMethodSymbol)
        {
            Plan.Calls = resolution.References.Count(token => token.Parent is { } node && CSharpMatches.Classify(node) == MatchKind.Call);
        }

        OtherUses = resolution.References.Count - Plan.Calls;
    }
}
