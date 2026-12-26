using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class PlannedFactoryLocation
{
    public required SyntaxTree Tree { get; set; }
    public int Start { get; set; }
}
