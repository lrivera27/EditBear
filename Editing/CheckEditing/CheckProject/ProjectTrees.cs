using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class ProjectTrees
{
    public required SyntaxTree[] Root { get; set; }
    public required Dictionary<string, SyntaxTree[]> Libraries { get; set; }
}
