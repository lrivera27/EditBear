using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class GenerationRules
{
    private const int MaximumComponentLength = 255;

    public bool ClassName(string name) =>
        name.Length > 0 && char.IsUpper(name[0]) && SyntaxFacts.IsValidIdentifier(name);

    public bool NamespaceName(string name) =>
        name.Split('.').All(part => SyntaxFacts.IsValidIdentifier(part) && SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None);

    public string ParameterName(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    public string Escape(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    public string Newline(string source) => source.Contains("\r\n") ? "\r\n" : "\n";

    public bool Reserved(string name)
    {
        var upper = name.ToUpperInvariant();
        return upper is "CON" or "PRN" or "AUX" or "NUL"
            || upper.Length == 4 && upper[..3] is "COM" or "LPT" && "123456789¹²³".Contains(upper[3]);
    }

    public string? ValidatePaths(GenerationPlan plan, bool verify)
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in plan.Changes)
        {
            var path = Path.GetFullPath(change.Path);
            if (!targets.Add(path))
            {
                return $"Path affected by multiple steps: {path}";
            }
        }

        foreach (var change in plan.Changes)
        {
            var path = Path.GetFullPath(change.Path);
            var directory = Path.GetDirectoryName(path);
            while (directory != null)
            {
                var name = Path.GetFileName(directory);
                if (targets.Contains(directory))
                {
                    return $"Path affected by multiple steps: {directory}";
                }

                if (name.Length > MaximumComponentLength)
                {
                    return "Exceeded Windows directory-name limit.";
                }

                if (File.Exists(directory) || new DirectoryInfo(directory).LinkTarget != null)
                {
                    return $"'{directory}' must be a folder.";
                }

                directory = Path.GetDirectoryName(directory);
            }

            var filename = Path.GetFileName(path);
            if (filename.Length > MaximumComponentLength)
            {
                return "Exceeded class filename limit.";
            }

            var stem = Path.GetFileNameWithoutExtension(path);
            if (Reserved(stem))
            {
                return $"Windows reserved filename: {stem}";
            }

            if (!verify && change.Original == null && Path.Exists(path))
            {
                return $"File already exists: {path}";
            }
        }

        return null;
    }
}
