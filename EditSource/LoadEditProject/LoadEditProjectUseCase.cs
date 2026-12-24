using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;

namespace EditBear.EditSource;

internal class LoadEditProjectUseCase
{
    private const int MaximumRestoreBytes = 8 * 1024 * 1024;

    public ProjectLoadResult Execute(
        string root,
        List<string> references,
        bool projectReferences,
        EditProjectSources sources)
    {
        var options = new ProjectLoadOptions { Sources = sources.Host };
        if (references.Count > 0)
        {
            return RefactorProject.Load(root, references, SourceScope.Project, options);
        }

        var project = TryRestore(root, projectReferences, sources);
        if (project != null)
        {
            return new ProjectLoadResult { Project = project };
        }

        if (!projectReferences)
        {
            return RefactorProject.Load(root, references, SourceScope.Project, options);
        }

        var snapshot = new EditProjectReferences();
        var error = snapshot.Load(root, references);
        if (error.Length > 0)
        {
            return new ProjectLoadResult { Error = error };
        }

        options.ReplaceFramework = snapshot.IncludesFramework;
        return RefactorProject.Load(root, references, SourceScope.Project, options);
    }

    private static RefactorProject? TryRestore(string root, bool projectReferences, EditProjectSources sources)
    {
        try
        {
            var directory = new DirectoryInfo(root);
            if (root.StartsWith(@"\\") || root.StartsWith("//") || LocalReference.HasLinkedAncestor(directory)
                || LocalReference.Child(directory, "obj") is not { } obj)
            {
                return null;
            }

            // An explicitly requested snapshot must pass all its own checks, including stale and linked files
            if (projectReferences && obj.EnumerateFileSystemInfos("EditBear.references.json").Any())
            {
                return null;
            }

            var assets = LocalReference.FileIn(obj, "project.assets.json");
            var cache = LocalReference.FileIn(obj, "project.nuget.cache");
            if (assets is not { Length: <= MaximumRestoreBytes } || cache is not { Length: <= MaximumRestoreBytes }
                || directory.EnumerateFiles("*.csproj").Take(2).ToList() is not [var file])
            {
                return null;
            }

            var project = DirectReferenceProject.LocalProject(file.Name, root);
            if (project == null || !HasSuccessfulRestore(cache, project))
            {
                return null;
            }

            var settings = DirectReferenceProject.Read(project, allowTestProperties: true, restored: true);
            if (settings == null)
            {
                return null;
            }

            var framework = sources.ResolveFramework(settings);
            if (framework == null || !framework.UsesTargetingPack && !settings.Elements("ItemGroup").Any())
            {
                return null;
            }

            using var document = LocalReference.ReadJson(assets);
            var compiler = framework.CreateSources(sources.Host);
            var restored = new RestoredProject(project, settings, document.RootElement, framework, compiler);
            return restored.Load();
        }
        catch (Exception error) when (LocalReference.CannotRead(error))
        {
            // Never keep partial metadata. The caller still requires the ordinary compiler or snapshot checks
            return null;
        }
    }

    private static bool HasSuccessfulRestore(FileInfo cache, FileInfo project)
    {
        using var document = LocalReference.ReadJson(cache);
        var status = document.RootElement;
        return status.GetProperty("success").GetBoolean()
            && status.GetProperty("projectFilePath").GetString() == project.FullName;
    }
}
