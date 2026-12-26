using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Movement;

public class MovementProjectBuilder(MovementProject project)
{
    private readonly XElement root = new(project.Root);
    private readonly List<SyntaxTree> sources = [];
    private SyntaxTree? moved;
    private bool changed;

    public void Include(RewrittenSource source, IEnumerable<MovementProject> dependencies)
    {
        moved = source.Tree;

        foreach (var dependency in dependencies)
        {
            Add(dependency);
        }
    }

    public void Keep(List<RewrittenSource> remaining)
    {
        var trees = remaining.Select(source => source.Tree);
        sources.AddRange(trees);
    }

    public void Add(MovementProject dependency)
    {
        if (dependency == project || Reference(dependency) != null)
            return;

        var group = root.Element("ItemGroup");

        if (group == null)
        {
            group = new XElement("ItemGroup");
            root.Add(group);
        }

        var relative = Path.GetRelativePath(project.DirectoryName, dependency.FileName);
        var include = new XAttribute("Include", relative);
        var element = new XElement("ProjectReference", include);
        group.Add(element);
        changed = true;
    }

    public void Remove(MovementProject dependency)
    {
        var element = Reference(dependency);

        if (element == null)
            return;

        element.Remove();
        changed = true;
    }

    private XElement? Reference(MovementProject dependency)
    {
        return root
            .Descendants("ProjectReference")
            .FirstOrDefault(element =>
            {
                var include = element.Attribute("Include")?.Value.Replace('\\', Path.DirectorySeparatorChar);

                if (include == null)
                    return false;

                var path = Path.GetFullPath(include, project.DirectoryName);

                return SourcePaths.Comparer.Equals(path, dependency.FileName);
            });
    }

    public SourceChange? ProjectChange()
    {
        if (!changed)
            return null;

        var original = project.Original;
        var first = original.IndexOf("<Project", StringComparison.Ordinal);
        var last = original.LastIndexOf("</Project>", StringComparison.Ordinal);
        var newline = original.Contains("\r\n") ? "\r\n" : "\n";
        var body = root
            .ToString(SaveOptions.DisableFormatting)
            .ReplaceLineEndings(newline);
        var text = original[..first] + body + original[(last + "</Project>".Length)..];

        if (original == text)
            return null;

        return new SourceChange { Path = project.FileName, Original = original, Text = text };
    }

    public MovementProject Build()
    {
        var trees = sources.ToDictionary(tree => tree.FilePath, SourcePaths.Comparer);

        if (moved != null)
            trees.Add(moved.FilePath, moved);

        return new MovementProject
        {
            Name = project.Name,
            DirectoryName = project.DirectoryName,
            FileName = project.FileName,
            Root = root,
            Original = project.Original,
            Trees = trees
        };
    }
}
