using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear;

internal class FrameworkReferences
{
    private readonly Dictionary<string, PortableExecutableReference> cache = new(SourcePaths.Comparer);
    private readonly DotNetInstallation installation = new();
    private List<string>? targetingPack;

    public FrameworkReferences()
    {
    }

    public FrameworkReferences(IEnumerable<MetadataReference> loaded)
    {
        // Reuse immutable metadata only when the new compilation selects the same path
        foreach (var reference in loaded.OfType<PortableExecutableReference>())
        {
            if (reference.FilePath is string path)
                cache.TryAdd(path, reference);
        }
    }

    public bool UsesCompiler(SyntaxTree tree)
    {
        var source = tree
            .GetText()
            .ToString();

        return MayUseCompiler(source) && NamesCompiler(tree);
    }

    public bool UsesCompiler(string? source)
    {
        if (source == null || !MayUseCompiler(source))
            return false;

        var tree = CSharpSyntaxTree.ParseText(source);

        return NamesCompiler(tree);
    }

    private bool MayUseCompiler(string source) =>
        source.Contains("CodeAnalysis") || source.Contains(@"\u") || source.Contains(@"\U");

    private bool NamesCompiler(SyntaxTree tree)
    {
        var root = tree.GetRoot();

        if (HasCompilerName(root))
            return true;

        // The project checker also compiles branches that are inactive by default
        var inactive = root
            .DescendantTrivia()
            .Where(item => item.IsKind(SyntaxKind.DisabledTextTrivia));

        foreach (var block in inactive)
        {
            var text = block.ToFullString();

            if (!MayUseCompiler(text))
                continue;

            var branch = CSharpSyntaxTree
                .ParseText(text)
                .GetRoot();

            if (HasCompilerName(branch))
                return true;
        }

        return false;
    }

    private bool HasCompilerName(SyntaxNode root)
    {
        // Comments and string literals cannot opt a project into SDK assemblies
        foreach (var token in root.DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText != "CodeAnalysis")
                continue;

            var separator = token.GetPreviousToken();
            var owner = separator.GetPreviousToken();

            if (separator.IsKind(SyntaxKind.DotToken) && owner.ValueText == "Microsoft")
                return true;
        }

        return false;
    }

    public List<MetadataReference> Load(
        IEnumerable<string> libraries,
        bool coreOnly = false,
        bool includeCompiler = false,
        string? framework = null)
    {
        var netEight = framework == "net8.0";
        var paths = new List<string>();

        if (netEight)
        {
            targetingPack ??= installation.NetEightReferences();
            paths.AddRange(targetingPack);
        }

        var result = new List<MetadataReference>();

        if (RuntimeFeature.IsDynamicCodeSupported)
        {
            var managed = Managed(coreOnly, includeCompiler, netEight);
            paths.AddRange(managed);
        }
        else if (!netEight || includeCompiler)
        {
            var embedded = Embedded(coreOnly, includeCompiler, netEight);
            result.AddRange(embedded);
        }

        var explicitPaths = libraries.Select(Path.GetFullPath);
        paths.AddRange(explicitPaths);

        var loaded = ReadFiles(paths);
        result.AddRange(loaded);

        return result;
    }

    public List<MetadataReference> ReadFiles(IEnumerable<string> paths)
    {
        var result = new List<MetadataReference>();

        foreach (var path in paths.Distinct(SourcePaths.Comparer))
        {
            if (!cache.TryGetValue(path, out var reference))
            {
                reference = MetadataReference.CreateFromFile(path);
                cache.Add(path, reference);
            }

            result.Add(reference);
        }

        return result;
    }

    private IEnumerable<string> Managed(bool coreOnly, bool includeCompiler, bool netEight)
    {
        var runtime = RuntimeEnvironment.GetRuntimeDirectory();
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? throw new IOException("Missing runtime assemblies.");

        foreach (var path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileName(path);
            var platform = !netEight && path.StartsWith(runtime, SourcePaths.Comparison);
            var selected = platform && (!coreOnly || IsCoreLibrary(name));
            var compiler = includeCompiler && IsCompilerLibrary(name);

            if (selected || compiler)
                yield return path;
        }
    }

    private IEnumerable<MetadataReference> Embedded(bool coreOnly, bool includeCompiler, bool netEight)
    {
        // A standalone native executable has no managed runtime directory
        var assembly = typeof(FrameworkReferences).Assembly;
        using var resource = assembly.GetManifestResourceStream("metadata.zip") ?? throw new IOException("Missing framework metadata.");
        using var archive = new ZipArchive(resource);

        foreach (var entry in archive.Entries)
        {
            var compiler = IsCompilerLibrary(entry.Name);
            var platform = !netEight && (!coreOnly || IsCoreLibrary(entry.Name));
            var selected = compiler ? includeCompiler : platform;

            if (!selected)
                continue;

            if (!cache.TryGetValue(entry.Name, out var reference))
            {
                reference = ReadMetadata(entry);
                cache.Add(entry.Name, reference);
            }

            yield return reference;
        }
    }

    private bool IsCoreLibrary(string name) =>
        name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll";

    private bool IsCompilerLibrary(string name) =>
        name is "Microsoft.CodeAnalysis.dll" or "Microsoft.CodeAnalysis.CSharp.dll" or "Microsoft.CodeAnalysis.VisualBasic.dll";

    private PortableExecutableReference ReadMetadata(ZipArchiveEntry entry)
    {
        using var source = entry.Open();
        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)entry.Length), pinned: true);
        source.ReadExactly(bytes);

        // Roslyn borrows this address until the metadata module is disposed
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
        var module = ModuleMetadata.CreateFromMetadata(address, bytes.Length, () => GC.KeepAlive(bytes));
        var metadata = AssemblyMetadata.Create(module);

        return metadata.GetReference(filePath: entry.Name);
    }
}
