using EditBear.Writing;

namespace EditBear.Generation;

public class ValidateGenerationUseCase(SourceWriter writer, GenerationRules rules)
    : IUseCase<CompleteGenerationRequest, GenerationPlan>
{
    private const int MaximumComponentLength = 255;

    public Result<GenerationPlan> Execute(CompleteGenerationRequest request)
    {
        var plan = request.Plan;
        var verify = request.Mode == GenerationMode.Verify;

        try
        {
            // Reject duplicate targets before checking the directory layout
            var targets = new HashSet<string>(SourcePaths.Comparer);

            foreach (var change in plan.Changes)
            {
                var path = Path.GetFullPath(change.Path);

                if (!targets.Add(path))
                    return new Result<GenerationPlan>.Failure($"Path affected by multiple steps: {path}");
            }

            // Check parent folders and new destinations in plan order
            foreach (var change in plan.Changes)
            {
                var error = ValidateDestination(change, targets, verify);

                if (error != null)
                    return new Result<GenerationPlan>.Failure(error);
            }

            // Reused extraction files must still contain the declarations we found
            var conflict = verify ? null : CheckReusedFiles(plan, targets);

            return Result<GenerationPlan>.FromValidation(plan, conflict);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(error.Message);
        }
    }

    private string? ValidateDestination(SourceChange change, HashSet<string> targets, bool verify)
    {
        var path = Path.GetFullPath(change.Path);
        var directory = Path.GetDirectoryName(path);

        while (directory != null)
        {
            if (targets.Contains(directory))
                return $"Path affected by multiple steps: {directory}";

            var name = Path.GetFileName(directory);

            if (name.Length > MaximumComponentLength)
                return "Exceeded Windows directory-name limit.";

            if (File.Exists(directory) || new DirectoryInfo(directory).LinkTarget != null)
                return $"'{directory}' must be a folder.";

            directory = Path.GetDirectoryName(directory);
        }

        var filename = Path.GetFileName(path);

        if (filename.Length > MaximumComponentLength)
            return "Exceeded class filename limit.";

        var stem = Path.GetFileNameWithoutExtension(path);

        if (rules.Reserved(stem))
            return $"Windows reserved filename: {stem}";

        var requiresNewFile = !verify && change.Original == null;

        if (requiresNewFile && Path.Exists(path))
            return $"File already exists: {path}";

        return null;
    }

    private string? CheckReusedFiles(GenerationPlan plan, HashSet<string> targets)
    {
        foreach (var existing in plan.Reused)
        {
            if (targets.Contains(existing.Key) || writer.Read(existing.Key) != existing.Value)
                return $"Conflicting extraction: {existing.Key}";
        }

        return null;
    }
}
