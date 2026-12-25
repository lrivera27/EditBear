namespace EditBear.Editing;

public class ProjectScope
{
    public static string? Find(string path)
    {
        var folder = new FileInfo(path).Directory;
        while (folder != null)
        {
            var project = folder.EnumerateFiles("*.csproj").FirstOrDefault();
            if (project != null)
            {
                return project.FullName;
            }

            var boundary = Path.Combine(folder.FullName, ".git");
            if (Path.Exists(boundary))
            {
                return null;
            }

            folder = folder.Parent;
        }

        return null;
    }
}
