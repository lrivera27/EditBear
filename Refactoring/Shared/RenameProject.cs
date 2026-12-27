using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class RenameProject
{
    public required string Path { get; set; }
    public required XDocument Settings { get; set; }
    public required List<SyntaxTree> Trees { get; set; }
    public List<string> References { get; set; } = [];
    public bool RequiresPackages { get; set; }
}
