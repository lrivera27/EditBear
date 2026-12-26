using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ProjectDiscovery(LookupSourceFiles sourceFiles, ProjectSettings settings)
{
    public string? Collect(DiscoverLookupFilesResult files, string project)
    {
        var caller = LocalPath(".", project);
        var source = LocalPath(".", files.Request.Path);

        if (caller == null || source == null)
        {
            return "Expected a local calling project and source file without links.";
        }

        var callerError = CollectProjectFiles(caller, files.Paths);

        if (callerError != null)
        {
            return callerError;
        }

        var appRoot = XElement.Load(caller);
        var invalidCaller = settings.Validate(appRoot, true);

        if (invalidCaller != null)
        {
            return invalidCaller;
        }

        if (!files.Paths.Contains(source, StringComparer.OrdinalIgnoreCase))
        {
            return "File must be in the calling project.";
        }

        var include = appRoot.Descendants("ProjectReference").Single().Attribute("Include")?.Value;
        var root = Path.GetDirectoryName(caller) ?? ".";
        var library = LocalPath(root, include);

        if (library == null)
        {
            return "Expected a local ProjectReference without links.";
        }

        files.ImplicitUsings = settings.UsesImplicitUsings(appRoot);

        return CollectLibrary(files, library);
    }

    private string? CollectLibrary(DiscoverLookupFilesResult files, string library)
    {
        var libraryError = CollectProjectFiles(library, files.LibraryPaths);

        if (libraryError != null)
        {
            return libraryError;
        }

        var libraryRoot = XElement.Load(library);
        var invalidLibrary = settings.Validate(libraryRoot, false);

        if (invalidLibrary != null)
        {
            return invalidLibrary;
        }

        if (!files.LibraryPaths.Any(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return "Expected C# source in the direct ProjectReference.";
        }

        files.LibraryUsings = settings.UsesImplicitUsings(libraryRoot);

        return null;
    }

    private string? CollectProjectFiles(string project, List<string> paths)
    {
        var folder = Path.GetDirectoryName(project) ?? ".";

        if (HasInheritedSettings(folder))
        {
            return "Cannot verify inherited build settings.";
        }

        var error = CollectFiles(folder, paths);

        if (error != null)
        {
            return error;
        }

        if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
            paths.Count(path => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase)) != 1)
        {
            return "Expected one C# project without nested projects.";
        }

        return null;
    }

    private bool HasInheritedSettings(string folder)
    {
        var current = new DirectoryInfo(folder);

        while (current != null)
        {
            var props = Path.Combine(current.FullName, "Directory.Build.props");
            var targets = Path.Combine(current.FullName, "Directory.Build.targets");

            if (File.Exists(props) || File.Exists(targets))
            {
                return true;
            }

            if (current.FullName == Environment.CurrentDirectory)
            {
                break;
            }

            current = current.Parent;
        }

        return false;
    }

    private string? CollectFiles(string root, List<string> paths)
    {
        foreach (var file in Directory.GetFiles(root))
        {
            var extension = Path.GetExtension(file).ToLowerInvariant();

            if (!sourceFiles.IsSource(file) && extension is not (".csproj" or ".vbproj"))
            {
                continue;
            }

            if (IsLink(file))
            {
                return "Use local paths without links.";
            }

            paths.Add(file);
        }

        foreach (var child in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(child).ToLowerInvariant();

            if (name is "bin" or "obj" or ".git" or ".claude" or ".vs")
            {
                continue;
            }

            if (IsLink(child))
            {
                return "Use local paths without links.";
            }

            var error = CollectFiles(child, paths);

            if (error != null)
            {
                return error;
            }
        }

        return null;
    }

    private bool IsLink(string path)
    {
        var attributes = File.GetAttributes(path);

        return attributes.HasFlag(FileAttributes.ReparsePoint);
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

            if (relative == ".." || !Path.Exists(current) || IsLink(current))
            {
                return null;
            }
        }

        return File.Exists(current) ? current : null;
    }
}
