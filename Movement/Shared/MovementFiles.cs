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

    public string? Commit(MovementPlan plan, bool preview)
    {
        using var locks = new RemovalLocks();
        var paths = plan.Removals.Keys.ToList();
        if (plan.CopyDestination != null)
        {
            paths.Add(plan.CopyDestination);
        }

        foreach (var path in paths.Where(_ => !preview))
        {
            var busy = locks.Acquire(path);
            if (busy != null)
            {
                return busy;
            }
        }

        foreach (var change in plan.Changes.Where(change => change.Original != null))
        {
            var file = new FileInfo(change.Path);
            var failure = permissions.Validate(file);
            if (failure != null)
            {
                return failure;
            }
        }

        foreach (var removal in plan.Removals)
        {
            var failure = Verify(removal);
            if (failure != null)
            {
                return failure;
            }
        }

        if (preview)
        {
            return null;
        }

        var writeError = plan.CopyDestination == null
            ? writer.Apply(plan.Changes)
            : Copy(plan.CopyDestination, plan.Removals.Single());
        if (writeError != null)
        {
            return writeError;
        }

        foreach (var removal in plan.Removals)
        {
            var failure = Verify(removal);
            if (failure != null)
            {
                return failure;
            }

            File.Delete(removal.Key);
            if (Path.Exists(removal.Key))
            {
                return $"Removal failed for '{removal.Key}'.";
            }
        }

        return null;
    }

    private string? Copy(string destination, KeyValuePair<string, byte[]> source)
    {
        var invalid = Validate(destination, create: true, allowVisualBasic: true);
        if (invalid != null)
        {
            return invalid;
        }

        var folder = new FileInfo(destination).Directory ?? throw new IOException("Missing parent directory.");
        folder.Create();
        var temporary = Path.Combine(folder.FullName, $".editbear-{Guid.NewGuid():N}.tmp");
        var staged = false;
        try
        {
            using (var stream = permissions.CreateStage(temporary))
            {
                staged = true;
                stream.Write(source.Value);
            }

            permissions.Preserve(source.Key, temporary);
            var error = Verify(source);
            if (error != null)
            {
                return error;
            }

            if (!permissions.Matches(source.Key, temporary))
            {
                return $"Permissions changed since staging: '{source.Key}'.";
            }

            File.Move(temporary, destination);
            staged = false;
            var bytes = File.ReadAllBytes(destination);
            return bytes.AsSpan().SequenceEqual(source.Value) ? null : $"Verification failed for '{destination}'.";
        }
        finally
        {
            if (staged)
            {
                File.Delete(temporary);
            }
        }
    }

    private string? Verify(KeyValuePair<string, byte[]> removal)
    {
        var file = new FileInfo(removal.Key);
        var failure = permissions.Validate(file);
        if (failure != null)
        {
            return failure;
        }

        var bytes = File.ReadAllBytes(removal.Key);
        return bytes.AsSpan().SequenceEqual(removal.Value) ? null : $"Source changed: '{removal.Key}'.";
    }
}

