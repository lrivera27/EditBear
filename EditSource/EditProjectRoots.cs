using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class EditProjectRoots
{
    private readonly Dictionary<string, string?> _projects = new(StringComparer.OrdinalIgnoreCase);

    public string? Resolve(EditSourceRequest request, bool requireCheck)
    {
        // Comment replacements reparse the file and verify that all non-comment text is identical
        if (!requireCheck && request.Changes.All(change => change.Operation == EditOperation.ReplaceComment))
        {
            return null;
        }

        var directory = Directory.GetParent(request.SourcePath);
        if (directory == null || !File.Exists(request.SourcePath))
        {
            // Let the file planner report a missing target without loading an unrelated project
            return null;
        }

        var project = FindProject(directory);
        if (project != null)
        {
            return project;
        }

        if (!requireCheck && !request.Changes.Any(change => change.RequiresCSharpModel || change.DependencyPosition != null))
        {
            return null;
        }

        return LooseSourceRoot(directory);
    }

    private string? FindProject(DirectoryInfo directory)
    {
        if (_projects.TryGetValue(directory.FullName, out var known))
        {
            return known;
        }

        var project = Search(directory);
        _projects.Add(directory.FullName, project);
        return project;
    }

    private string? Search(DirectoryInfo directory)
    {
        if (directory.EnumerateFiles("*.csproj").Any())
        {
            return directory.FullName;
        }

        if (SourceFiles.IsCheckoutRoot(directory) || directory.Parent == null)
        {
            return null;
        }

        return FindProject(directory.Parent);
    }

    private static string LooseSourceRoot(DirectoryInfo directory)
    {
        // Keep --check's working-directory scope only for loose files inside that same checkout
        var workingDirectory = Environment.CurrentDirectory;
        for (var current = directory; current != null; current = current.Parent)
        {
            if (current.FullName.Equals(workingDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return workingDirectory;
            }

            if (SourceFiles.IsCheckoutRoot(current))
            {
                break;
            }
        }

        return directory.FullName;
    }
}
