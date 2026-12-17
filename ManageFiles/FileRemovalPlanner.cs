using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal static class FileRemovalPlanner
{
    internal static PlannedSourceEdit PlanFile(string path, string? destination)
    {
        var plan = new PlannedSourceEdit { RemoveSource = true };
        try
        {
            plan.Error = PrepareSource(plan, path);
            if (plan.Error.Length > 0)
            {
                return plan;
            }

            plan.Error = PrepareDestination(plan, destination);
            if (plan.Error.Length > 0)
            {
                return plan;
            }

            plan.Error = FileRemovalPaths.Validate(plan);
            if (plan.Error.Length > 0)
            {
                return plan;
            }

            plan.OriginalBytes = File.ReadAllBytes(plan.SourcePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            plan.Error = $"Could not plan removal of '{path}'. {exception.Message}";
        }

        return plan;
    }

    private static string PrepareSource(PlannedSourceEdit plan, string path)
    {
        var source = Path.GetFullPath(path);
        if (!SourceFiles.IsSource(source))
        {
            return "Choose a .cs or .vb source file.";
        }

        plan.SourcePath = source;
        plan.PreviewPaths = [source];
        return string.Empty;
    }

    private static string PrepareDestination(PlannedSourceEdit plan, string? destination)
    {
        if (destination == null)
        {
            return string.Empty;
        }

        var target = Path.GetFullPath(destination);
        var directory = Path.GetDirectoryName(target);
        var extension = Path.GetExtension(plan.SourcePath);
        var targetExtension = Path.GetExtension(target);
        if (directory == null || !extension.Equals(targetExtension, StringComparison.OrdinalIgnoreCase))
        {
            return $"Choose a destination with the same '{extension}' extension.";
        }

        plan.Destinations = [target];
        plan.DestinationDirectory = directory;
        plan.PreviewPaths.Add(target);
        return string.Empty;
    }
}
