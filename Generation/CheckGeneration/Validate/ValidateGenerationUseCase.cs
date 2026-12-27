using System.Security.AccessControl;
using EditBear.Writing;

namespace EditBear.Generation;

public class ValidateGenerationUseCase(SourceWriter writer, GenerationRules rules)
    : IUseCase<CheckGenerationRequest, GenerationPlan>
{
    private const int MaximumComponentLength = 255;

    public Result<GenerationPlan> Execute(CheckGenerationRequest request)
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

            // Catch blocked replacements before creating any dependent files
            if (request.Mode is GenerationMode.Apply or GenerationMode.ImplicitApply)
                CheckReplacements(plan);

            // Require the current interface for both generation and verification
            if (plan.ContractPath != null && writer.Read(plan.ContractPath) != plan.OriginalContract)
                return new Result<GenerationPlan>.Failure("Interface changed during planning.");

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

            if (OperatingSystem.IsWindows() && rules.Reserved(name))
                return $"Windows reserved directory name: {name}";

            if (File.Exists(directory) || new DirectoryInfo(directory).LinkTarget != null)
                return $"'{directory}' must be a folder.";

            directory = Path.GetDirectoryName(directory);
        }

        var filename = Path.GetFileName(path);

        if (filename.Length > MaximumComponentLength)
            return "Exceeded class filename limit.";

        var stem = Path.GetFileNameWithoutExtension(path);

        if (OperatingSystem.IsWindows() && rules.Reserved(stem))
            return $"Windows reserved filename: {stem}";

        var requiresNewFile = !verify && change.Original == null;

        if (requiresNewFile && Path.Exists(path))
            return $"File already exists: {path}";

        return null;
    }

    private void CheckReplacements(GenerationPlan plan)
    {
        if (!OperatingSystem.IsWindows())
            return;

        foreach (var change in plan.Changes.Where(change => change.Original != null))
        {
            // Open the existing file with the access a rename needs, without modifying it
            var file = new FileInfo(change.Path);
            using var probe = file.Create(
                FileMode.Open,
                FileSystemRights.Delete,
                FileShare.ReadWrite | FileShare.Delete,
                1,
                FileOptions.None,
                null);
        }
    }

    private string? CheckReusedFiles(GenerationPlan plan, HashSet<string> targets)
    {
        var reused = plan.Changes.SelectMany(change => change.RequiredFiles);

        foreach (var existing in reused)
        {
            if (targets.Contains(existing.Key) || writer.Read(existing.Key) != existing.Value)
                return $"Conflicting extraction: {existing.Key}";
        }

        return null;
    }
}
