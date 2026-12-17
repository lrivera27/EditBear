using EditBear.FileEdits;

namespace EditBear.ManageFiles;

internal static class FileRemovalPaths
{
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
        var sourceError = SourceFiles.ValidateWritableSource(source);
        if (sourceError.Length > 0)
        {
            return sourceError;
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
