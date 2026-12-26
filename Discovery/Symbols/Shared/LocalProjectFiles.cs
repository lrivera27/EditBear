namespace EditBear.Discovery.Symbols;

public class LocalProjectFiles
{
    public string? Resolve(string root, string? path)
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

    public Result<List<string>> Collect(string project)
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
}
