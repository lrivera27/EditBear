using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class TypeChanges
{
    public string? Error { get; set; }
    public bool NeedsLegacy { get; set; }
    public bool NeedsImport { get; set; }
    public bool UsesTarget { get; set; }
    public HashSet<string> Dependencies { get; } = [];
    public List<TextChange> Changes { get; } = [];
}
