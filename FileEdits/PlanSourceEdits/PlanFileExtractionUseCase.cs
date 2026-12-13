using System.Text.RegularExpressions;

namespace EditBear.FileEdits;

internal class PlanFileExtractionUseCase(PlanSourceEditUseCase planSourceEdit)
{
    private const int MaximumFileNameLength = 255;
    private const string SourceExtension = ".cs";

    public PlannedSourceEdit Execute(
        FileExtractionRequest request,
        Func<string, SourceEditContent> planContent)
    {
        var planned = new PlannedSourceEdit();
        if (string.IsNullOrWhiteSpace(request.SourcePath))
        {
            planned.Error = $"Supply a .cs source file and at least one {request.DeclarationKind} name.";
            return planned;
        }

        var validationError = request.DiscoverNames ? string.Empty : ValidateNames(request.Names, request.DeclarationKind);
        if (validationError.Length > 0)
        {
            planned.Error = validationError;
            return planned;
        }

        try
        {
            var sourcePath = Path.GetFullPath(request.SourcePath);
            var extension = Path.GetExtension(sourcePath);
            if (!string.Equals(extension, SourceExtension, StringComparison.OrdinalIgnoreCase))
            {
                planned.Error = $"Choose an existing .cs source file. Received '{sourcePath}'.";
                return planned;
            }

            planned = planSourceEdit.Execute(sourcePath, planContent);
            if (planned.Error.Length > 0)
            {
                return planned;
            }

            if (request.DiscoverNames)
            {
                var nameError = ValidateNames(planned.Content.Sources.Keys, request.DeclarationKind);
                if (nameError.Length > 0)
                {
                    planned.Error = $"'{sourcePath}': {nameError}";
                    return planned;
                }
            }

            return PlanDestinations(planned, request.DestinationSubdirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            planned.Error = $"Could not plan extraction for '{request.SourcePath}'. {exception.Message}";
        }

        return planned;
    }

    private static PlannedSourceEdit PlanDestinations(PlannedSourceEdit planned, string subdirectory)
    {
        var directory = planned.DestinationDirectory;
        if (subdirectory.Length > 0)
        {
            var currentName = Path.GetFileName(directory);
            if (!string.Equals(currentName, subdirectory, StringComparison.OrdinalIgnoreCase))
            {
                directory = Path.Combine(directory, subdirectory);
            }
        }

        planned.Error = ValidateDestinations(planned.SourcePath, directory, planned.Content);
        if (planned.Error.Length > 0)
        {
            return planned;
        }

        planned.DestinationDirectory = directory;
        planned.Destinations = planned.Content.Sources.Keys.Select(name => Path.Combine(directory, name + SourceExtension)).ToList();
        var newFiles = planned.Destinations.Where(destination => !File.Exists(destination));
        planned.PreviewPaths.AddRange(newFiles);
        return planned;
    }

    private static string ValidateNames(IReadOnlyCollection<string> names, string declarationKind)
    {
        if (names.Count == 0)
        {
            return $"Supply a .cs source file and at least one {declarationKind} name.";
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (name.Length + SourceExtension.Length > MaximumFileNameLength)
            {
                return $"'{name}{SourceExtension}' exceeds the {MaximumFileNameLength}-character file name limit.";
            }

            if (!Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]*\z")
                || Regex.IsMatch(name, @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return $"'{name}' is not a supported {declarationKind} file name.";
            }

            if (!seenNames.Add(name))
            {
                return $"'{name}' would produce a duplicate destination file.";
            }
        }

        return string.Empty;
    }

    internal static string ValidateDestinations(string sourcePath, string destinationDirectory, SourceEditContent plan)
    {
        if (File.Exists(destinationDirectory)
            || (Directory.Exists(destinationDirectory) && File.GetAttributes(destinationDirectory).HasFlag(FileAttributes.ReparsePoint)))
        {
            return $"'{destinationDirectory}' must be a regular folder.";
        }

        foreach (var entry in plan.Sources)
        {
            var destination = Path.Combine(destinationDirectory, entry.Key + SourceExtension);
            if (string.Equals(destination, sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                return $"'{entry.Key}' is already in its destination file.";
            }

            if (Directory.Exists(destination) || (File.Exists(destination) && !IsExistingOutput(destination, entry.Value)))
            {
                return $"'{destination}' conflicts with the requested extraction.";
            }
        }

        return string.Empty;
    }

    internal static bool IsExistingOutput(string path, string expectedSource)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            return false;
        }

        var existingSource = File.ReadAllText(path);
        return string.Equals(existingSource, expectedSource, StringComparison.Ordinal);
    }
}
