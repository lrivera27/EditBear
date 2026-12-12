using System.Text.RegularExpressions;

namespace EditBear.FileEdits;

internal class PlanFileExtractionUseCase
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
            if (!string.Equals(Path.GetExtension(sourcePath), SourceExtension, StringComparison.OrdinalIgnoreCase))
            {
                planned.Error = $"Choose an existing .cs source file. Received '{sourcePath}'.";
                return planned;
            }

            planned = new PlanSourceEditUseCase().Execute(sourcePath, planContent);
            if (planned.Error.Length > 0)
            {
                return planned;
            }

            var extraction = planned.Content;
            var sourceDirectory = Path.GetDirectoryName(sourcePath)!;
            var destinationDirectory = sourceDirectory;
            var subdirectory = request.DestinationSubdirectory;
            if (subdirectory.Length > 0 && !string.Equals(Path.GetFileName(sourceDirectory), subdirectory, StringComparison.OrdinalIgnoreCase))
            {
                destinationDirectory = Path.Combine(sourceDirectory, subdirectory);
            }

            if (request.DiscoverNames)
            {
                var nameError = ValidateNames(extraction.Sources.Keys, request.DeclarationKind);
                if (nameError.Length > 0)
                {
                    planned.Error = $"'{sourcePath}': {nameError}";
                    return planned;
                }
            }

            var destinationError = ValidateDestinations(sourcePath, destinationDirectory, extraction);
            if (destinationError.Length > 0)
            {
                planned.Error = destinationError;
                return planned;
            }

            var destinations = extraction.Sources.Keys.Select(name => Path.Combine(destinationDirectory, name + SourceExtension)).ToList();
            planned.DestinationDirectory = destinationDirectory;
            planned.Destinations = destinations;
            planned.PreviewPaths.AddRange(destinations.Where(destination => !File.Exists(destination)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            planned.Error = $"Could not plan extraction for '{request.SourcePath}'. {exception.Message}";
        }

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
        return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            && string.Equals(File.ReadAllText(path), expectedSource, StringComparison.Ordinal);
    }
}
