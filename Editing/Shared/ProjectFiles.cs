using System.Text.RegularExpressions;
using System.Xml.Linq;
using EditBear.Writing;

namespace EditBear.Editing;

public class ProjectFiles
{
    private const string Imports = "global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;";

    public static SourceChange? ImplicitUsings(string options)
    {
        if (!Regex.IsMatch(options, @"<ImplicitUsings>\s*(?:enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase))
            return null;

        return new SourceChange { Path = "ImplicitUsings.g.cs", Original = Imports, Text = Imports };
    }

    public static List<string>? NamespaceImports(XDocument settings)
    {
        var imports = new List<string>();
        var declarations = settings
            .Descendants()
            .Where(element => element.Name.LocalName.Equals("Using", StringComparison.OrdinalIgnoreCase));

        foreach (var declaration in declarations)
        {
            var count = declaration
                .Attributes()
                .Count();
            var name = (string?)declaration.Attribute("Include");

            if (count != 1 || declaration.HasElements || name == null)
                return null;

            if (!Regex.IsMatch(name, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*\z"))
                return null;

            imports.Add($"global using global::{name};");
        }

        return imports;
    }

    public List<SourceChange> ReadFiles(
        DirectoryInfo folder,
        List<SourceChange> changes,
        List<SourceChange>? targets = null)
    {
        var planned = changes.ToDictionary(c => Path.GetFullPath(c.Path), SourcePaths.Comparer);
        var files = new List<SourceChange>();
        var reader = new SourceWriter();

        foreach (var path in Paths(folder))
        {
            if (planned.Remove(path, out var item))
            {
                files.Add(item);

                continue;
            }

            var text = reader.Read(path);
            files.Add(new SourceChange { Path = path, Original = text, Text = text });
        }

        if (targets == null || planned.Count == 0)
            return files;

        // Include explicit targets inside excluded directories without scanning their siblings
        foreach (var target in targets)
        {
            var path = Path.GetFullPath(target.Path);

            if (planned.Remove(path, out var missing))
                files.Add(missing);
        }

        return files;
    }

    private IEnumerable<string> Paths(DirectoryInfo folder)
    {
        foreach (var file in folder
            .EnumerateFiles("*.cs")
            .OrderBy(f => f.Name))
        {
            yield return file.FullName;
        }

        var children = folder
            .EnumerateDirectories()
            .OrderBy(child => child.Name)
            .Where(IsSourceDirectory)
            .SelectMany(Paths);

        foreach (var path in children)
        {
            yield return path;
        }
    }

    private bool IsSourceDirectory(DirectoryInfo child)
    {
        if (child.Name is "bin" or "obj" or ".git" or ".claude" || child.LinkTarget != null)
            return false;

        var boundary = Path.Combine(child.FullName, ".git");

        if (Path.Exists(boundary))
            return false;

        return !child
            .EnumerateFiles("*.csproj")
            .Any();
    }
}
