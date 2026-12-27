namespace EditBear.Editing;

public class ProjectScope
{
    private readonly Dictionary<string, string?> projects = new(SourcePaths.Comparer);

    public string? Find(string path)
    {
        var folder = new FileInfo(path).Directory;

        if (folder == null)
            return null;

        if (projects.TryGetValue(folder.FullName, out var project))
            return project;

        var nearest = FindNearest(folder);
        projects.Add(folder.FullName, nearest);

        return nearest;
    }

    private string? FindNearest(DirectoryInfo? folder)
    {
        while (folder != null)
        {
            var project = folder
                .EnumerateFiles("*.csproj")
                .FirstOrDefault();

            if (project != null)
                return project.FullName;

            var boundary = Path.Combine(folder.FullName, ".git");

            if (Path.Exists(boundary))
                return null;

            folder = folder.Parent;
        }

        return null;
    }
}
