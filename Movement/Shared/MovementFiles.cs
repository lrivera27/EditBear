using EditBear.Writing;

namespace EditBear.Movement;

public class MovementFiles(SourceWriter writer)
{
    private readonly CheckPermissions permissions = new();

    public string Read(string path) => writer.Read(path);

    public string? Validate(string path, bool create = false, bool allowVisualBasic = false)
    {
        var extension = Path.GetExtension(path);
        var valid = extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || allowVisualBasic && extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
        if (!valid || path.StartsWith("--") || path.IndexOfAny(['*', '?']) >= 0
            || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path)))
        {
            return $"Invalid source path '{path}'.";
        }

        var file = new FileInfo(path);
        var root = Path.GetPathRoot(file.FullName) ?? string.Empty;
        if (file.FullName[root.Length..].Contains(':'))
        {
            return $"Invalid source path '{path}'.";
        }

        for (var parent = file.Directory; parent != null; parent = parent.Parent)
        {
            if (File.Exists(parent.FullName) || parent.LinkTarget != null)
            {
                return $"Invalid parent '{parent.FullName}'.";
            }
        }

        if (create)
        {
            return Path.Exists(path) || file.LinkTarget != null ? $"File already exists: '{path}'." : null;
        }

        return permissions.Validate(file);
    }

    public string? RemoveAfterWrite(string path, MovementPlan plan)
    {
        var full = Path.GetFullPath(path);
        var data = File.ReadAllBytes(full);
        return plan.Removals.TryAdd(full, data) ? null : $"Duplicate source '{path}'.";
    }
}
