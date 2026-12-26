using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ProjectDiscovery(ProjectSettings settings)
{
    public Result<PrepareLookupResult> Collect(LookupRequest request, string project)
    {
        var caller = LocalPath(".", project);
        var source = LocalPath(".", request.Path);

        if (caller == null || source == null)
        {
            return new Result<PrepareLookupResult>.Failure("Expected a local calling project and source file without links.");
        }

        var app = CollectProjectFiles(caller);

        if (app.Error != null)
        {
            return new Result<PrepareLookupResult>.Failure(app.Error);
        }

        var appRoot = XElement.Load(caller);
        var invalidCaller = settings.Validate(appRoot, true);

        if (invalidCaller != null)
        {
            return new Result<PrepareLookupResult>.Failure(invalidCaller);
        }

        if (!app.Paths.Contains(source, StringComparer.OrdinalIgnoreCase))
        {
            return new Result<PrepareLookupResult>.Failure("File must be in the calling project.");
        }

        var library = FindLibrary(caller, appRoot);

        if (library == null)
        {
            return new Result<PrepareLookupResult>.Failure("Expected a local ProjectReference without links.");
        }

        var dependency = CollectProjectFiles(library);

        if (dependency.Error != null)
        {
            return new Result<PrepareLookupResult>.Failure(dependency.Error);
        }

        var libraryRoot = XElement.Load(library);
        var invalidLibrary = settings.Validate(libraryRoot, false);

        if (invalidLibrary != null)
        {
            return new Result<PrepareLookupResult>.Failure(invalidLibrary);
        }

        if (!dependency.Paths.Any(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return new Result<PrepareLookupResult>.Failure("Expected C# source in the direct ProjectReference.");
        }

        var files = new PrepareLookupResult
        {
            Request = request,
            Paths = app.Paths,
            ImplicitUsings = settings.UsesImplicitUsings(appRoot),
            LibraryPaths = dependency.Paths,
            LibraryUsings = settings.UsesImplicitUsings(libraryRoot)
        };

        return new Result<PrepareLookupResult>.Success(files);
    }

    private ProjectFiles CollectProjectFiles(string project)
    {
        var folder = Path.GetDirectoryName(project) ?? ".";

        if (HasInheritedSettings(folder))
        {
            return new ProjectFiles { Error = "Cannot verify inherited build settings." };
        }

        var files = CollectFiles(folder);

        if (files.Error != null)
        {
            return files;
        }

        var singleProject = project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            && files.Paths.Count(path => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase)) == 1;

        if (!singleProject)
        {
            return new ProjectFiles { Error = "Expected one C# project without nested projects." };
        }

        return files;
    }

    private string? FindLibrary(string caller, XElement appRoot)
    {
        var include = appRoot
            .Descendants("ProjectReference")
            .Single()
            .Attribute("Include")?.Value;
        var root = Path.GetDirectoryName(caller) ?? ".";

        return LocalPath(root, include);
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

    private ProjectFiles CollectFiles(string root)
    {
        var files = new ProjectFiles();

        foreach (var file in Directory.GetFiles(root))
        {
            var extension = Path
                .GetExtension(file)
                .ToLowerInvariant();

            if (!file.HasSourceFileExtension() && extension is not (".csproj" or ".vbproj"))
            {
                continue;
            }

            if (IsLink(file))
            {
                return new ProjectFiles { Error = "Use local paths without links." };
            }

            files.Paths.Add(file);
        }

        foreach (var child in Directory.EnumerateDirectories(root))
        {
            var name = Path
                .GetFileName(child)
                .ToLowerInvariant();

            if (name is "bin" or "obj" or ".git" or ".claude" or ".vs")
            {
                continue;
            }

            if (IsLink(child))
            {
                return new ProjectFiles { Error = "Use local paths without links." };
            }

            var nested = CollectFiles(child);

            if (nested.Error != null)
            {
                return nested;
            }

            files.Paths.AddRange(nested.Paths);
        }

        return files;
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
