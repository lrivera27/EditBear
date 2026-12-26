using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class TypeReferences
{
    public bool NeedsLegacy { get; set; }
    public bool NeedsImport { get; set; }
    public bool UsesTarget { get; set; }
    public HashSet<string> Dependencies { get; set; } = [];
    public List<TextChange> Changes { get; set; } = [];
}
