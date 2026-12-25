using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class ReadScopeUseCase(SourceDecoder decoder)
{
    public LookupScope Execute(LookupRequest request, IEnumerable<FileInfo> files)
    {
        var scope = new LookupScope();
        try
        {
            if (request.Project != null)
            {
                scope.Error = ReadProjects(scope, request.Project, request.Path);
                return scope;
            }

            var root = request.Verb == "definition" ? "." : request.Path;
            var paths = new List<string>();
            if (File.Exists(root) && IsSource(root))
            {
                paths.Add(root);
            }
            else if (Directory.Exists(root))
            {
                paths.AddRange(files.Select(file => file.FullName));
            }
            else
            {
                return new() { Error = $"Choose an existing directory or .cs or .vb file. Received '{root}'." };
            }

            var projects = paths.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase));
            scope.ImplicitUsings = request.RequiresBinding && projects.Any(UsesImplicitUsings);
            scope.ReadFailure = Parse(paths, scope.Sources, request.Verb == "definition");
            return scope;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new() { Error = exception.Message };
        }
    }

    private bool UsesImplicitUsings(string project)
    {
        var xml = XDocument.Load(project);
        return xml.Descendants("ImplicitUsings").Any(node => node.Value is "enable" or "true");
    }

    private bool IsSource(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension is ".cs" or ".vb";
    }

    private bool IsTest(string name)
    {
        return Regex.IsMatch(name, @"(^|\.)(Unit)?Tests?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private void Collect(string root, List<string> paths, bool excludeTests, bool strict)
    {
        var files = Directory.GetFiles(root).ToList();
        var projects = files.Where(file => Regex.IsMatch(file, @"\.(cs|vb)proj$", RegexOptions.IgnoreCase)).ToList();
        var directory = new DirectoryInfo(root);
        if (excludeTests && (IsTest(directory.Name) ||
            (projects.Count > 0 && projects.All(project => IsTest(Path.GetFileNameWithoutExtension(project))))))
        {
            return;
        }

        foreach (var file in files)
        {
            if (!IsSource(file) && !projects.Contains(file))
            {
                continue;
            }

            if (excludeTests && Regex.IsMatch(file, @"Tests?\.(?i:cs|vb)$"))
            {
                continue;
            }

            if (SkipLink(file, strict))
            {
                continue;
            }

            paths.Add(file);
        }

        foreach (var child in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(child).ToLowerInvariant();
            if (name is "bin" or "obj" or ".git" or ".claude" or ".vs" || SkipLink(child, strict))
            {
                continue;
            }

            var git = Path.Combine(child, ".git");
            if (!strict && (Directory.Exists(git) || File.Exists(git)))
            {
                continue;
            }

            Collect(child, paths, excludeTests, strict);
        }
    }

    private bool SkipLink(string path, bool strict)
    {
        var attributes = File.GetAttributes(path);
        var link = attributes.HasFlag(FileAttributes.ReparsePoint);
        if (strict && link)
        {
            throw new IOException("Use local paths without links.");
        }

        return link;
    }

    private string? Parse(List<string> paths, List<SyntaxTree> trees, bool onlyCSharp)
    {
        var files = paths.Where(IsSource)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path))
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var vb = file.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
            if (vb && onlyCSharp)
            {
                continue;
            }

            try
            {
                var bytes = File.ReadAllBytes(file);
                var text = decoder.DecodeIfSupported(bytes);
                if (text == null)
                {
                    var fullPath = Path.GetFullPath(file);
                    return $"Unsupported encoding in '{fullPath}'.";
                }

                var tree = vb
                    ? VisualBasicSyntaxTree.ParseText(text, path: file)
                    : CSharpSyntaxTree.ParseText(text, path: file);
                trees.Add(tree);
            }
            catch (DecoderFallbackException)
            {
                return $"Unsupported encoding: {file}";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return $"{file}: {exception.Message}";
            }
        }

        return null;
    }

    private string? ReadProjects(LookupScope scope, string project, string file)
    {
        var caller = LocalPath(".", project);
        var source = LocalPath(".", file);
        if (caller == null || source == null)
        {
            return "Expected a local calling project and source file without links.";
        }

        var app = new List<string>();
        var failure = ValidateProject(caller, app, true);
        if (failure != null)
        {
            return failure;
        }

        if (!app.Contains(source, StringComparer.OrdinalIgnoreCase))
        {
            return "File must be in the calling project.";
        }

        var xml = XDocument.Load(caller);
        var include = xml.Descendants("ProjectReference").Single().Attribute("Include")?.Value;
        var root = Path.GetDirectoryName(caller) ?? ".";
        var library = LocalPath(root, include);
        if (library == null)
        {
            return "Expected a local ProjectReference without links.";
        }

        var lib = new List<string>();
        var libraryFailure = ValidateProject(library, lib, false);
        if (libraryFailure != null)
        {
            return libraryFailure;
        }

        if (!lib.Any(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return "Expected C# source in the direct ProjectReference.";
        }

        scope.LibraryUsings = UsesImplicitUsings(library);
        scope.ImplicitUsings = UsesImplicitUsings(caller);
        return Parse(lib, scope.Library, true) ?? Parse(app, scope.Sources, true);
    }

    private string? LocalPath(string root, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['$', ':', '*', '?', '%']) >= 0)
        {
            return null;
        }

        var local = path.Replace('\\', '/');
        if (local.StartsWith('/'))
        {
            return null;
        }

        var current = Path.GetFullPath(root);
        foreach (var part in local.Split('/'))
        {
            var next = Path.Combine(current, part);
            current = Path.GetFullPath(next);
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, current);
            if (relative == ".." || !Path.Exists(current) || SkipLink(current, false))
            {
                return null;
            }
        }

        return File.Exists(current) ? current : null;
    }

    private string? ValidateProject(string project, List<string> paths, bool caller)
    {
        var folder = Path.GetDirectoryName(project) ?? ".";
        var current = new DirectoryInfo(folder);
        while (current != null)
        {
            var props = Path.Combine(current.FullName, "Directory.Build.props");
            var targets = Path.Combine(current.FullName, "Directory.Build.targets");
            if (File.Exists(props) || File.Exists(targets))
            {
                return "Cannot verify inherited build settings.";
            }

            if (current.FullName == Environment.CurrentDirectory)
            {
                break;
            }

            current = current.Parent;
        }

        Collect(folder, paths, false, true);
        if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
            paths.Count(path => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase)) != 1)
        {
            return "Expected one C# project without nested projects.";
        }

        var root = XElement.Load(project);
        if (root.Name != "Project" || root.Attributes().Count() != 1 ||
            root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk" ||
            root.Descendants("TargetFramework").Count() != 1 ||
            root.Descendants("TargetFramework").First().Value != "net10.0" ||
            root.Descendants("ImplicitUsings").Any(node => node.Value is not ("enable" or "disable" or "true" or "false")) ||
            root.Descendants("Nullable").Any(node => node.Value is not ("enable" or "disable" or "annotations" or "warnings")) ||
            root.Elements().Any(node => node.Name != "PropertyGroup" && node.Name != "ItemGroup") ||
            root.Elements("PropertyGroup").Any(group => group.HasAttributes || group.Elements().Any(node =>
                node.HasAttributes || node.HasElements || node.Name.LocalName is not ("TargetFramework" or "ImplicitUsings" or "Nullable"))))
        {
            return "Expected plain net10.0 Microsoft.NET.Sdk settings.";
        }

        var groups = root.Elements("ItemGroup").ToList();
        var items = groups.Elements().ToList();
        if (!caller)
        {
            return items.Count == 0 ? null : "Library cannot have further references.";
        }

        if (groups.Any(group => group.HasAttributes) || items.Count != 1 ||
            items[0].Name != "ProjectReference" || items[0].HasElements || items[0].Attributes().Count() != 1 ||
            items[0].Attribute("Include") == null)
        {
            return "Expected one unconditional ProjectReference.";
        }

        return null;
    }
}
