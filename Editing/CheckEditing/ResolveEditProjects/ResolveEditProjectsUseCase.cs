namespace EditBear.Editing;

public class ResolveEditProjectsUseCase(List<string> references)
    : IUseCase<ResolveEditProjectsRequest, List<EditProject>>
{
    public Result<List<EditProject>> Execute(ResolveEditProjectsRequest request)
    {
        try
        {
            // Keep one target per project or standalone source directory
            var resolved = Resolve(request);

            if (resolved is not Result<List<EditProject>>.Success { Value: var projects })
                return resolved;

            // Restored inputs require exactly one project and no explicit libraries
            var incompatible = references.Count != 0 || projects.Count != 1;

            if (request.ProjectReferences && incompatible)
                return new Result<List<EditProject>>.Failure("Use --project-references for one project without --reference.");

            return resolved;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<List<EditProject>>.Failure(exception.Message);
        }
    }

    private Result<List<EditProject>> Resolve(ResolveEditProjectsRequest request)
    {
        var projects = new List<EditProject>();
        var byScope = new Dictionary<string, EditProject>(SourcePaths.Comparer);

        // Recheck project boundaries after planning, once per source directory
        var scopes = new ProjectScope();

        foreach (var change in request.Changes)
        {
            if (!request.CheckedPaths.Contains(change.Path))
                continue;

            var project = scopes.Find(change.Path);
            var directory = new FileInfo(project ?? change.Path).Directory;

            if (directory == null)
                return new Result<List<EditProject>>.Failure("Missing source folder.");

            var scope = project ?? directory.FullName;

            if (!byScope.TryGetValue(scope, out var target))
            {
                target = new EditProject
                {
                    Changes = request.Changes,
                    Directory = directory,
                    References = new ReadRestoredReferencesRequest { Project = project, Required = request.ProjectReferences }
                };
                byScope.Add(scope, target);
                projects.Add(target);
            }

            target.Targets.Add(change);
        }

        return new Result<List<EditProject>>.Success(projects);
    }
}
