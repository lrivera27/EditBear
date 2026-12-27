using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Movement;

public class RewrittenSource
{
    public required SyntaxTree Tree { get; set; }
    public SourceChange? Change { get; set; }
    public List<string> ExpectedBindings { get; set; } = [];
    public bool UsesTarget { get; set; }
    public HashSet<string> Dependencies { get; set; } = [];
    public bool Moving { get; set; }
}
