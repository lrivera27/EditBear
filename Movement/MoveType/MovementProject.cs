using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class MovementProject
{
    public required string FileName { get; set; }
    public required string Original { get; set; }
    public required XElement Root { get; set; }
    public required string DirectoryName { get; set; }
    public required string Name { get; set; }
    public Dictionary<string, SyntaxTree> Trees { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<MovementProject, XElement> Edges { get; } = [];
    public CSharpCompilation? Compilation { get; set; }
    public bool Changed { get; set; }

    public void Add(MovementProject dependency)
    {
        if (dependency == this || Edges.ContainsKey(dependency))
        {
            return;
        }

        var group = Root.Element("ItemGroup");
        if (group == null)
        {
            group = new XElement("ItemGroup");
            Root.Add(group);
        }

        var relative = Path.GetRelativePath(DirectoryName, dependency.FileName);
        var include = new XAttribute("Include", relative);
        var element = new XElement("ProjectReference", include);
        group.Add(element);
        Edges.Add(dependency, element);
        Changed = true;
    }

    public void Remove(MovementProject dependency)
    {
        if (Edges.Remove(dependency, out var element))
        {
            element.Remove();
            Changed = true;
        }
    }

    public string Render()
    {
        if (!Changed)
        {
            return Original;
        }

        var first = Original.IndexOf("<Project", StringComparison.Ordinal);
        var last = Original.LastIndexOf("</Project>", StringComparison.Ordinal);
        var newline = Original.Contains("\r\n") ? "\r\n" : "\n";
        var body = Root.ToString(SaveOptions.DisableFormatting).ReplaceLineEndings(newline);
        return Original[..first] + body + Original[(last + "</Project>".Length)..];
    }
}
