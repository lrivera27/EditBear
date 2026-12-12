using System.Text.RegularExpressions;

namespace EditBear.CreateClasses;

internal class PlanClassFilesUseCase
{
    private const int MaximumPathComponentLength = 255;

    private static readonly Regex NamespacePattern = new(@"\A[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*\z");
    private static readonly Regex WindowsDeviceName = new(
        @"\A(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> ReservedIdentifiers = new(
        """
        abstract as base bool break byte case catch char checked class const continue decimal default delegate do double
        else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal
        is lock long namespace new null object operator out override params private protected public readonly ref return
        sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked
        unsafe ushort using virtual void volatile while __arglist __makeref __reftype __refvalue
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    public PlannedClassFiles Execute(CreateClassFilesRequest request)
    {
        if (!NamespacePattern.IsMatch(request.Namespace) || request.Namespace.Split('.').Any(ReservedIdentifiers.Contains))
        {
            return Failure($"'{request.Namespace}' is not a supported C# namespace. Use dot-separated ASCII identifiers.");
        }

        var createClasses = new CreateClassesUseCase();
        var generated = createClasses.Execute(request.Classes);
        if (!generated.Succeeded)
        {
            return Failure(generated.Error);
        }

        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < generated.Classes.Count; index++)
        {
            var fileName = request.Classes.ClassNames[index] + ".cs";
            var declaration = generated.Classes[index].ReplaceLineEndings("\n");
            if (!sources.TryAdd(fileName, $"namespace {request.Namespace};\n\n{declaration}\n"))
            {
                return Failure($"Multiple class names map to '{Path.Combine(request.DirectoryPath, fileName)}'.");
            }
        }

        return PlanFiles(request.DirectoryPath, sources);
    }

    internal static PlannedClassFiles PlanFiles(string directoryPath, Dictionary<string, string> sources)
    {
        try
        {
            var directory = Path.TrimEndingDirectorySeparator(directoryPath);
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

    private static PlannedClassFiles Failure(string error)
    {
        return new PlannedClassFiles { Error = error };
    }
}
