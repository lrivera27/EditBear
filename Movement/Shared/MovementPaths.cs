using EditBear.Writing;

namespace EditBear.Movement;

public class MovementPaths
{
    private readonly CheckPermissions permissions = new();

    public string? Validate(string path, bool create = false, bool allowVisualBasic = false)
    {
        if (!IsSourcePath(path, allowVisualBasic))
            return $"Invalid source path '{path}'.";

        var file = new FileInfo(path);
        var root = Path.GetPathRoot(file.FullName) ?? string.Empty;

        if (file.FullName[root.Length..].Contains(':'))
            return $"Invalid source path '{path}'.";

        for (var parent = file.Directory; parent != null; parent = parent.Parent)
        {
            if (File.Exists(parent.FullName) || parent.LinkTarget != null)
                return $"Invalid parent '{parent.FullName}'.";
        }

        if (create)
            return Path.Exists(path) || file.LinkTarget != null ? $"File already exists: '{path}'." : null;

        return permissions.Validate(file);
    }

    private bool IsSourcePath(string path, bool allowVisualBasic)
    {
        var extension = Path.GetExtension(path);
        var csharp = extension.Equals(".cs", StringComparison.OrdinalIgnoreCase);
        var visualBasic = allowVisualBasic && extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);

        if (!csharp && !visualBasic)
            return false;

        var option = path.StartsWith("--");
        var wildcard = path.IndexOfAny(['*', '?']) >= 0;

        if (option || wildcard)
            return false;

        var name = Path.GetFileNameWithoutExtension(path);

        return !string.IsNullOrWhiteSpace(name);
    }
}
