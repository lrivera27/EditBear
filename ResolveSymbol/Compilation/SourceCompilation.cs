using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Xml;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ResolveSymbol;

internal static class SourceCompilation
{
    // Inspect source only. Do not run MSBuild, load target assemblies or execute generators
    public static CompilationLoad Create(string path, SourceScope scope, bool excludeTests = false)
    {
        var visualBasicFiles = new List<string>();
        var incomplete = string.Empty;
        var trees = new List<SyntaxTree>();
        var implicitUsings = false;
        var usesCompilerApi = false;
        var directory = new DirectoryInfo(path);
        var files = directory.Exists
            ? SourceFiles.Enumerate(directory, IsInput, scope, excludeTests).ToList()
            : [new FileInfo(path)];
        var parsed = new SyntaxTree[files.Count];
        var failures = SourceFiles.AnalyzeInParallel(files.Count, index =>
        {
            var file = files[index];
            if (file.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
            {
                var source = SourceFiles.Read(file.FullName);
                parsed[index] = CSharpSyntaxTree.ParseText(source, path: file.FullName);
            }
        });

        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            if (file.Extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                implicitUsings |= HasImplicitUsings(file);
                continue;
            }

            if (file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
            {
                visualBasicFiles.Add(file.FullName);
                continue;
            }

            if (failures[index] is { } failure)
            {
                return new CompilationLoad { Error = $"Search incomplete. {failure.Message}" };
            }

            var tree = parsed[index];
            var source = tree.GetText().ToString();
            // Most target projects never reference the SDK's compiler API assemblies
            usesCompilerApi |= source.Contains("CodeAnalysis") || source.Contains(@"\u") || source.Contains(@"\U");
            var root = tree.GetRoot();
            if (root.ContainsDiagnostics)
            {
                var syntaxError = root.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
                if (syntaxError != null)
                {
                    return new CompilationLoad { Error = $"Fix the C# syntax error first. {syntaxError}" };
                }
            }

            if (root.ContainsDirectives && root.DescendantTrivia().Any(item => item.IsKind(SyntaxKind.IfDirectiveTrivia)))
            {
                incomplete = $"Review conditional compilation in '{file.FullName}'. Only active branches were searched.";
            }

            trees.Add(tree);
        }

        if (implicitUsings)
        {
            var globalUsings = CSharpSyntaxTree.ParseText("""
                global using System;
                global using System.Collections.Generic;
                global using System.IO;
                global using System.Linq;
                global using System.Net.Http;
                global using System.Threading;
                global using System.Threading.Tasks;
                """);
            trees.Add(globalUsings);
        }

        return Compile(trees, usesCompilerApi, visualBasicFiles, incomplete);
    }

    public static IReadOnlyList<T> AnalyzeFiles<T>(this CSharpCompilation compilation, Func<SyntaxTree, T> analyze)
    {
        var trees = compilation.SyntaxTrees;
        if (trees.Length == 1)
        {
            return [analyze(trees[0])];
        }

        // Keep diagnostics and references in source order regardless of completion order
        var results = new T[trees.Length];
        Parallel.For(0, trees.Length, index => results[index] = analyze(trees[index]));
        return results;
    }

    private static bool IsInput(string path)
    {
        return SourceFiles.IsSource(path) || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasImplicitUsings(FileInfo project)
    {
        using var stream = project.OpenRead();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "ImplicitUsings")
            {
                return reader.ReadElementContentAsString().Trim().ToLowerInvariant() is "enable" or "true";
            }
        }

        return false;
    }

    private static bool IsCompilerLibrary(string path)
    {
        var name = Path.GetFileName(path);
        return name is "Microsoft.CodeAnalysis.dll" or "Microsoft.CodeAnalysis.CSharp.dll" or "Microsoft.CodeAnalysis.VisualBasic.dll";
    }

    private static CompilationLoad Compile(
        List<SyntaxTree> trees,
        bool usesCompilerApi,
        List<string> visualBasicFiles,
        string incomplete)
    {
        IReadOnlyList<MetadataReference> references;
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string paths && paths.Length > 0)
        {
            var libraries = paths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Distinct()
                .Where(path => usesCompilerApi || !IsCompilerLibrary(path))
                .ToList();
            var loaded = new MetadataReference[libraries.Count];
            var failures = SourceFiles.AnalyzeInParallel(libraries.Count, index =>
            {
                loaded[index] = MetadataReference.CreateFromFile(libraries[index]);
            });

            if (failures.FirstOrDefault(item => item != null) is { } failure)
            {
                return new CompilationLoad { Error = $"Search incomplete. {failure.Message}" };
            }

            references = loaded;
        }
        else
        {
            references = EmbeddedReferences(usesCompilerApi);
        }

        if (references.Count == 0)
        {
            return new CompilationLoad { Error = "Missing offline framework metadata. Rebuild EditBear with the .NET SDK." };
        }

        // Top-level statements need an executable target even in a loose source snapshot
        var topLevel = trees.Any(tree => tree.GetCompilationUnitRoot().Members.Any(member => member is GlobalStatementSyntax));
        var output = topLevel ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        var options = new CSharpCompilationOptions(output, allowUnsafe: true);
        var compilation = CSharpCompilation.Create("EditBearAnalysis", trees, references, options);
        return new CompilationLoad { Compilation = compilation, VisualBasicFiles = visualBasicFiles, Incomplete = incomplete };
    }

    private static IReadOnlyList<MetadataReference> EmbeddedReferences(bool usesCompilerApi)
    {
        // Native AOT has no managed runtime assemblies on disk
        using var first = OpenReferences();
        if (first == null)
        {
            return [];
        }

        // Each reader needs a separate stream position. Bound the copies of the ZIP directory
        const int maxReaders = 4;
        var readers = Math.Min(Environment.ProcessorCount, maxReaders);
        var references = new MetadataReference?[first.Entries.Count];
        Parallel.For(0, readers, reader =>
        {
            using var additional = reader == 0 ? null : OpenReferences();
            var entries = (additional ?? first).Entries;
            for (var index = reader; index < entries.Count; index += readers)
            {
                var entry = entries[index];
                if (usesCompilerApi || !IsCompilerLibrary(entry.Name))
                {
                    references[index] = ReadMetadata(entry);
                }
            }
        });

        // Keep manifest order independent of which reader finishes first
        return references.OfType<MetadataReference>().ToList();
    }

    private static ZipArchive? OpenReferences()
    {
        var stream = typeof(SourceCompilation).Assembly.GetManifestResourceStream("metadata.zip");
        return stream == null ? null : new ZipArchive(stream);
    }

    private static MetadataReference ReadMetadata(ZipArchiveEntry entry)
    {
        using var source = entry.Open();
        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)entry.Length), pinned: true);
        source.ReadExactly(bytes);

        // Roslyn borrows the pointer. Keep the pinned buffer alive for the lifetime of the module
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
        var module = ModuleMetadata.CreateFromMetadata(address, bytes.Length, () => GC.KeepAlive(bytes));
        return AssemblyMetadata.Create(module).GetReference();
    }
}
