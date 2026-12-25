using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ParameterGroup
{
    public required IMethodSymbol Method { get; set; }
    public int First { get; set; }
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Properties { get; } = [];
}
