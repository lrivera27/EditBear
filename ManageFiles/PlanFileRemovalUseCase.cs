using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal class PlanFileRemovalUseCase
{
    public PlannedSourceEdit Execute(string path, string? destination = null)
    {
        var plan = new PlannedSourceEdit { RemoveSource = true };
        try
        {
            var source = Path.GetFullPath(path);
            if (!SourceFiles.IsSource(source))
            {
                plan.Error = "Choose a .cs or .vb source file.";
                return plan;
            }

            plan.SourcePath = source;
            plan.PreviewPaths = [source];
            if (destination != null)
            {
                var target = Path.GetFullPath(destination);
                var directory = Path.GetDirectoryName(target);
                var extension = Path.GetExtension(source);
                if (directory == null || !extension.Equals(Path.GetExtension(target), StringComparison.OrdinalIgnoreCase))
                {
                    plan.Error = $"Choose a destination with the same '{extension}' extension.";
                    return plan;
                }

                plan.Destinations = [target];
                plan.DestinationDirectory = directory;
                plan.PreviewPaths.Add(target);
            }

            plan.Error = Validate(plan);
            if (plan.Error.Length == 0)
            {
                plan.OriginalBytes = File.ReadAllBytes(source);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            plan.Error = $"Could not plan removal of '{path}'. {exception.Message}";
        }

        return plan;
    }

    internal static string Validate(PlannedSourceEdit plan)
    {
        foreach (var path in plan.Destinations.Prepend(plan.SourcePath))
        {
            var error = ValidatePath(path);
            if (error.Length > 0)
            {
                return error;
            }
        }

        var source = plan.SourcePath;
        var sourceError = PlanSourceEditUseCase.ValidateSource(source);
        if (sourceError.Length > 0)
        {
            return sourceError;
        }

        if (File.GetAttributes(source).HasFlag(FileAttributes.ReadOnly))
        {
            return $"Choose a writable source file. Received '{source}'.";
        }

        if (plan.Destinations is [var target] && Path.Exists(target))
        {
            return $"Destination '{target}' already exists.";
        }

        return string.Empty;
    }

    private static string ValidatePath(string path)
    {
        if (OperatingSystem.IsWindows() && Path.GetFileName(path).Contains(':'))
        {
            return $"Choose a regular file without a stream name. Received '{path}'.";
        }

        // A linked ancestor could redirect a removal or a new copy outside the selected folder
        for (var directory = Path.GetDirectoryName(path); directory != null; directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(directory) || Directory.Exists(directory) && File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
            {
                return $"'{directory}' must be a regular folder.";
            }
        }

        return string.Empty;
    }
}
