using System.Text;
using System.Text.RegularExpressions;

namespace EditBear.ExtractEnums;

internal class EnumExtractionPlanner
{
    public PlannedEnumExtraction Plan(ExtractEnumsRequest request)
    {
        var planned = new PlannedEnumExtraction();
        var validationError = ValidateRequest(request);
        if (validationError.Length > 0)
        {
            planned.Error = validationError;
            return planned;
        }

        try
        {
            var sourcePath = Path.GetFullPath(request.SourcePath);
            if (!string.Equals(Path.GetExtension(sourcePath), ".cs", StringComparison.OrdinalIgnoreCase))
            {
                planned.Error = $"Choose an existing .cs source file. Received '{sourcePath}'.";
                return planned;
            }

            var sourceDirectory = Path.GetDirectoryName(sourcePath)!;
            var typesDirectory = sourceDirectory;
            if (!string.Equals(Path.GetFileName(sourceDirectory), "Types", StringComparison.OrdinalIgnoreCase))
            {
                typesDirectory = Path.Combine(sourceDirectory, "Types");
            }

            var sourceError = ValidateSource(sourcePath);
            if (sourceError.Length > 0)
            {
                planned.Error = sourceError;
                return planned;
            }

            var sourceBytes = File.ReadAllBytes(sourcePath);
            var encoding = GetSourceEncoding(sourceBytes);
            var source = encoding.GetString(sourceBytes.AsSpan(encoding.Preamble.Length));

            var extractor = new CSharpEnumExtractor();
            var extraction = extractor.Plan(source, request.EnumNames);
            if (extraction.Error.Length > 0)
            {
                planned.Error = $"'{sourcePath}': {extraction.Error}";
                return planned;
            }

            var destinationError = ValidateDestinations(sourcePath, typesDirectory, extraction);
            if (destinationError.Length > 0)
            {
                planned.Error = destinationError;
                return planned;
            }

            var destinations = extraction.EnumSources.Keys.Select(name => Path.Combine(typesDirectory, name + ".cs")).ToList();
            planned.SourcePath = sourcePath;
            planned.TypesDirectory = typesDirectory;
            planned.OriginalBytes = sourceBytes;
            planned.Encoding = encoding;
            planned.Extraction = extraction;
            planned.Destinations = destinations;
            planned.NewDestinations = destinations.Where(destination => !File.Exists(destination)).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            planned.Error = $"Could not plan extraction for '{request.SourcePath}'. {exception.Message}";
        }

        return planned;
    }

    public static string ValidateSource(string sourcePath)
    {
        var backupPath = ExtractionFileWriter.SourceBackupPath(sourcePath);
        if (File.Exists(backupPath))
        {
            return $"A previous extraction left a recovery copy at '{backupPath}'. Review it before retrying.";
        }

        if (!File.Exists(sourcePath))
        {
            return $"Choose an existing .cs source file. Could not find '{sourcePath}'.";
        }

        if (File.GetAttributes(sourcePath).HasFlag(FileAttributes.ReparsePoint))
        {
            return $"Choose a regular .cs source file. Received '{sourcePath}'.";
        }

        return string.Empty;
    }

    private static string ValidateRequest(ExtractEnumsRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SourcePath) || request.EnumNames.Count == 0)
        {
            return "Supply a .cs source file and at least one enum name.";
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in request.EnumNames)
        {
            if (!Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]*\z")
                || Regex.IsMatch(name, @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return $"'{name}' is not a supported enum file name.";
            }

            if (!seenNames.Add(name))
            {
                return $"'{name}' would produce a duplicate destination file.";
            }
        }

        return string.Empty;
    }

    private static Encoding GetSourceEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
        }

        // UTF-32 little endian starts with the same bytes as UTF-16 little endian
        if (bytes.StartsWith<byte>([0xFF, 0xFE, 0x00, 0x00]))
        {
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0x00, 0x00, 0xFE, 0xFF]))
        {
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true);
        }

        if (bytes.StartsWith<byte>([0xFF, 0xFE]))
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        if (bytes.StartsWith<byte>([0xFE, 0xFF]))
        {
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    }

    public static string ValidateDestinations(string sourcePath, string typesDirectory, EnumExtractionPlan plan)
    {
        if (File.Exists(typesDirectory)
            || (Directory.Exists(typesDirectory) && File.GetAttributes(typesDirectory).HasFlag(FileAttributes.ReparsePoint)))
        {
            return $"'{typesDirectory}' must be a regular folder.";
        }

        foreach (var entry in plan.EnumSources)
        {
            var destination = Path.Combine(typesDirectory, entry.Key + ".cs");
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

    public static bool IsExistingOutput(string path, string expectedSource)
    {
        return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            && string.Equals(File.ReadAllText(path), expectedSource, StringComparison.Ordinal);
    }
}
