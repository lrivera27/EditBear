using System.Text.RegularExpressions;

namespace EditBear.CreateClasses;

internal static class ClassFilePaths
{
    private const int MaximumPathComponentLength = 255;

    private static readonly Regex WindowsDeviceName = new(
        @"\A(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static PlannedClassFiles Plan(string directoryPath, Dictionary<string, string> sources)
    {
        try
        {
            var fullPath = Path.GetFullPath(directoryPath);
            var directory = Path.TrimEndingDirectorySeparator(fullPath);
            var directoryError = ValidateDirectory(directory);
            if (directoryError.Length > 0)
            {
                return Failure(directoryError);
            }

            var plan = new PlannedClassFiles { DirectoryPath = directory };
            foreach (var source in sources)
            {
                var fileName = source.Key;
                var destination = Path.Combine(directory, fileName);
                if (fileName.Length > MaximumPathComponentLength)
                {
                    return Failure($"'{fileName}' exceeds the {MaximumPathComponentLength}-character class filename limit.");
                }

                if (OperatingSystem.IsWindows() && WindowsDeviceName.IsMatch(fileName))
                {
                    return Failure($"'{destination}' uses a reserved Windows file name.");
                }

                if (GetExistingAttributes(destination).HasValue)
                {
                    return Failure($"'{destination}' already exists.");
                }

                plan.Sources.Add(destination, source.Value);
                plan.Destinations.Add(destination);
            }

            plan.PreviewPaths = plan.Destinations;
            return plan;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure($"Could not plan class creation in '{directoryPath}'. {exception.Message}");
        }
    }

    private static PlannedClassFiles Failure(string error)
    {
        return new PlannedClassFiles { Error = error };
    }

    internal static string ValidateDirectory(string directory)
    {
        for (var path = directory; path is not null; path = Path.GetDirectoryName(path))
        {
            var name = Path.GetFileName(path);
            if (OperatingSystem.IsWindows() && name.Length > MaximumPathComponentLength)
            {
                return $"'{path}' exceeds the {MaximumPathComponentLength}-character Windows directory-name limit.";
            }

            if (OperatingSystem.IsWindows() && WindowsDeviceName.IsMatch(name))
            {
                return $"'{path}' uses a reserved Windows directory name.";
            }

            var attributes = GetExistingAttributes(path);
            if (attributes.HasValue && !Directory.Exists(path))
            {
                return $"'{path}' must be a folder.";
            }
        }

        return string.Empty;
    }

    private static FileAttributes? GetExistingAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
