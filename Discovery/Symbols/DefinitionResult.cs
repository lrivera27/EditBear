using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class DefinitionResult
{
    public required string Symbol { get; set; }
    public FileLinePositionSpan? Location { get; set; }
}
