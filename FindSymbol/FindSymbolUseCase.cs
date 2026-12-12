using EditBear.FileEdits;

namespace EditBear.FindSymbol;

internal class FindSymbolUseCase
{
    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", "bin", "obj", "node_modules",
    };

    public IEnumerable<SymbolMatch> Execute(string name, string path)
    {
        var root = new DirectoryInfo(path);
        var files = root.Exists ? Sources(root) : [new FileInfo(path)];
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
            var source = ReadSource(file.FullName);
            var matches = file.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                ? CSharpMatches.Find(source, name)
                : VisualBasicMatches.Find(source, name);
            foreach (var match in matches)
            {
                match.Path = relative;
                yield return match;
            }
        }
    }

    private static string ReadSource(string path)
    {
        try
        {
            return FileContent.Decode(File.ReadAllBytes(path), out _);
        }
        catch (System.Text.DecoderFallbackException)
        {
            throw new IOException($"Unsupported encoding in '{path}'.");
        }
    }

    internal static bool IsSource(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb";
    }

    private static IEnumerable<FileInfo> Sources(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (entry is FileInfo file && IsSource(file.Name))
            {
                yield return file;
            }

            if (entry is DirectoryInfo child && !IgnoredDirectories.Contains(child.Name))
            {
                foreach (var source in Sources(child))
                {
                    yield return source;
                }
            }
        }
    }
}
