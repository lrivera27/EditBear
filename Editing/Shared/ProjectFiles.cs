using EditBear.Writing;

namespace EditBear.Editing;

public class ProjectFiles
{
    public List<SourceChange> ReadFiles(DirectoryInfo folder, List<SourceChange> changes)
    {
        var planned = changes.ToDictionary(c => Path.GetFullPath(c.Path), StringComparer.OrdinalIgnoreCase);
        var files = new List<SourceChange>();
        var reader = new SourceWriter();
        foreach (var path in Paths(folder))
        {
            if (planned.TryGetValue(path, out var item))
            {
                files.Add(item);
                continue;
            }

            var text = reader.Read(path);
            files.Add(new SourceChange { Path = path, Original = text, Text = text });
        }

        return files;
    }

    private IEnumerable<string> Paths(DirectoryInfo folder)
    {
        foreach (var file in folder.EnumerateFiles("*.cs").OrderBy(f => f.Name))
        {
            yield return file.FullName;
        }

        foreach (var child in folder.EnumerateDirectories().OrderBy(d => d.Name))
        {
            if (child.Name is "bin" or "obj" or ".git" or ".claude" || child.LinkTarget != null
                || Path.Exists(Path.Combine(child.FullName, ".git")) || child.EnumerateFiles("*.csproj").Any())
            {
                continue;
            }

            foreach (var path in Paths(child))
            {
                yield return path;
            }
        }
    }

}
