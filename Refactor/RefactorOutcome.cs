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
    public int SelectedMembers { get; set; }
    public string? Pattern => Step switch
    {
        RenameRequest { Pattern: not null } rename => rename.Selector,
        ChangeSignatureRequest { HasPattern: true } signature => signature.Selector,
        _ => null,
    };

    public RefactorOutcome(IRefactorStep step)
    {
        Step = step;
    }

    public void RecordRename(List<SymbolResolution> resolutions)
    {
        Name = Pattern ?? resolutions[0].Target.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
        Plan.Declarations = resolutions.Sum(item => item.Declarations.Count);
        var contracts = resolutions.SelectMany(item => item.Interfaces).Distinct(StringComparer.Ordinal);
        Plan.InterfaceName = string.Join(", ", contracts);
        Plan.Calls = resolutions.Where(item => item.Target is IMethodSymbol)
            .SelectMany(item => item.References)
            .Count(token => token.Parent is { } node && CSharpMatches.Classify(node) == MatchKind.Call);
        OtherUses = resolutions.Sum(item => item.References.Count) - Plan.Calls;
    }
}
