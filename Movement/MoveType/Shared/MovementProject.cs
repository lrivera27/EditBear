using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace EditBear.Movement;

public class MovementProject
{
    public required string FileName { get; set; }
    public required string Original { get; set; }
    public required XElement Root { get; set; }
    public required string DirectoryName { get; set; }
    public required string Name { get; set; }
    public Dictionary<string, SyntaxTree> Trees { get; set; } = new(SourcePaths.Comparer);
}
