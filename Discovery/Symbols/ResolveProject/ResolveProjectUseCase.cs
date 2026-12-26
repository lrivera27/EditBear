using System.Xml;
using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ResolveProjectUseCase : IUseCase<LookupRequest, PrepareLookupResult>
{
    public Result<PrepareLookupResult> Execute(LookupRequest request)
    {
        if (!request.IsDefinition || request.Project == null)
            return new Result<PrepareLookupResult>.Failure("Expected a definition with a calling project.");

        try
        {
            // Restrict both input paths to local files without links
            var caller = LocalPath(".", request.Project);
            var source = LocalPath(".", request.Path);

            if (caller == null || source == null)
                return new Result<PrepareLookupResult>.Failure("Expected a local calling project and source file without links.");

            // Check the caller before following its one unconditional reference
            var app = CollectProjectFiles(caller);

            if (app is not Result<List<string>>.Success { Value: var callerFiles })
                return app.PropagateFailure<PrepareLookupResult>();

            // Only plain SDK projects have predictable compile inputs
            var appRoot = XElement.Load(caller);
            var invalidCaller = ValidateSettings(appRoot, caller: true);

            if (invalidCaller != null)
                return new Result<PrepareLookupResult>.Failure(invalidCaller);

            if (!callerFiles.Contains(source, SourcePaths.Comparer))
                return new Result<PrepareLookupResult>.Failure("File must be in the calling project.");

            // Follow the reference relative to the calling project
            var library = FindLibrary(caller, appRoot);

            if (library == null)
                return new Result<PrepareLookupResult>.Failure("Expected a local ProjectReference without links.");

            // Reject inherited settings, links and nested projects in the library
            var dependency = CollectProjectFiles(library);

            if (dependency is not Result<List<string>>.Success { Value: var libraryFiles })
                return dependency.PropagateFailure<PrepareLookupResult>();

            // Require a standalone library with C# sources
            var libraryRoot = XElement.Load(library);
            var invalidLibrary = ValidateSettings(libraryRoot, caller: false);

            if (invalidLibrary != null)
                return new Result<PrepareLookupResult>.Failure(invalidLibrary);

            if (!libraryFiles.Any(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
                return new Result<PrepareLookupResult>.Failure("Expected C# source in the direct ProjectReference.");

            // Keep the sources and implicit imports separate for each compilation
            var files = new PrepareLookupResult
            {
                Request = request,
                Paths = callerFiles,
                ImplicitUsings = appRoot.UsesImplicitUsings(),
                LibraryPaths = libraryFiles,
                LibraryUsings = libraryRoot.UsesImplicitUsings()
            };

            return new Result<PrepareLookupResult>.Success(files);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return new Result<PrepareLookupResult>.Failure(error.Message);
        }
    }

    private string? LocalPath(string root, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['$', ':', '*', '?', '%']) >= 0)
            return null;

        var local = path.Replace('\\', '/');

        if (local.StartsWith('/'))
            return null;

        var current = Path.GetFullPath(root);

        foreach (var part in local.Split('/'))
        {
            var next = Path.Combine(current, part);
            current = Path.GetFullPath(next);
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, current);

            if (relative == ".." || !Path.Exists(current) || IsLink(current))
                return null;
        }

        return File.Exists(current) ? current : null;
    }

    private Result<List<string>> CollectProjectFiles(string project)
    {
        var folder = Path.GetDirectoryName(project) ?? ".";

        if (HasInheritedSettings(folder))
            return new Result<List<string>>.Failure("Cannot verify inherited build settings.");

        var files = CollectFiles(folder);

        if (files is not Result<List<string>>.Success { Value: var paths })
            return files;

        var singleProject = project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            && paths.Count(path => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase)) == 1;

        if (!singleProject)
            return new Result<List<string>>.Failure("Expected one C# project without nested projects.");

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
                return true;

            if (current.FullName == Environment.CurrentDirectory)
                break;

            current = current.Parent;
        }

        return false;
    }

    private Result<List<string>> CollectFiles(string root)
    {
        var files = new List<string>();

        foreach (var file in Directory.GetFiles(root))
        {
            var extension = Path
                .GetExtension(file)
                .ToLowerInvariant();

            if (!file.HasSourceFileExtension() && extension is not (".csproj" or ".vbproj"))
                continue;

            if (IsLink(file))
                return new Result<List<string>>.Failure("Use local paths without links.");

            files.Add(file);
        }

        foreach (var child in Directory.EnumerateDirectories(root))
        {
            var name = Path
                .GetFileName(child)
                .ToLowerInvariant();

            if (name is "bin" or "obj" or ".git" or ".claude" or ".vs")
                continue;

            if (IsLink(child))
                return new Result<List<string>>.Failure("Use local paths without links.");

            var nested = CollectFiles(child);

            if (nested is not Result<List<string>>.Success { Value: var paths })
                return nested;

            files.AddRange(paths);
        }

        return new Result<List<string>>.Success(files);
    }

    private bool IsLink(string path)
    {
        var attributes = File.GetAttributes(path);

        return attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    private string? ValidateSettings(XElement root, bool caller)
    {
        if (!IsPlainSdkProject(root) || !HasSupportedProperties(root))
            return "Expected plain net10.0 Microsoft.NET.Sdk settings.";

        var groups = root
            .Elements("ItemGroup")
            .ToList();
        var items = groups
            .Elements()
            .ToList();

        if (!caller)
            return items.Count == 0 ? null : "Library cannot have further references.";

        var conditionalGroup = groups.Any(group => group.HasAttributes);

        if (conditionalGroup || items.Count != 1 || !IsProjectReference(items[0]))
            return "Expected one unconditional ProjectReference.";

        return null;
    }

    private bool IsPlainSdkProject(XElement root)
    {
        if (root.Name != "Project" || root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk")
            return false;

        var attributeCount = root
            .Attributes()
            .Count();

        if (attributeCount != 1)
            return false;

        return root
            .Elements()
            .All(node => node.Name == "PropertyGroup" || node.Name == "ItemGroup");
    }

    private bool HasSupportedProperties(XElement root)
    {
        var frameworks = root
            .Descendants("TargetFramework")
            .ToList();

        if (frameworks.Count != 1 || frameworks[0].Value != "net10.0")
            return false;

        var invalidImports = root
            .Descendants("ImplicitUsings")
            .Any(node => node.Value is not ("enable" or "disable" or "true" or "false"));

        if (invalidImports)
            return false;

        var invalidNullable = root
            .Descendants("Nullable")
            .Any(node => node.Value is not ("enable" or "disable" or "annotations" or "warnings"));

        if (invalidNullable)
            return false;

        return root
            .Elements("PropertyGroup")
            .All(IsSupportedGroup);
    }

    private bool IsSupportedGroup(XElement group)
    {
        if (group.HasAttributes)
            return false;

        return group
            .Elements()
            .All(IsSupportedProperty);
    }

    private bool IsSupportedProperty(XElement property)
    {
        return !property.HasAttributes && !property.HasElements &&
            property.Name.LocalName is "TargetFramework" or "ImplicitUsings" or "Nullable";
    }

    private bool IsProjectReference(XElement item)
    {
        if (item.Name != "ProjectReference" || item.HasElements)
            return false;

        var attributeCount = item
            .Attributes()
            .Count();

        return attributeCount == 1 && item.Attribute("Include") != null;
    }
}
