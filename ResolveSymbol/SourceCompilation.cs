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
    public static CSharpCompilation? Create(string path, List<string> visualBasicFiles, out string error, out string incomplete)
    {
        error = string.Empty;
        incomplete = string.Empty;
        var trees = new List<SyntaxTree>();
        var implicitUsings = false;
        var usesCompilerApi = false;
        var directory = new DirectoryInfo(path);
        var files = directory.Exists ? SourceFiles.Enumerate(directory, IsInput).ToList() : [new FileInfo(path)];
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
                error = $"Search incomplete. {failure.Message}";
                return null;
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
                    error = $"Fix the C# syntax error first. {syntaxError}";
                    return null;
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
            trees.Add(CSharpSyntaxTree.ParseText("""
                global using System;
                global using System.Collections.Generic;
                global using System.IO;
                global using System.Linq;
                global using System.Net.Http;
                global using System.Threading;
                global using System.Threading.Tasks;
                """));
        }

        var references = FrameworkReferences(usesCompilerApi, out error);
        if (error.Length > 0)
        {
            return null;
        }

        if (references.Count == 0)
        {
            error = "Missing offline framework metadata. Rebuild EditBear with the .NET SDK.";
            return null;
        }

        // Top-level statements need an executable target even in a loose source snapshot
        var topLevel = trees.Any(tree => tree.GetCompilationUnitRoot().Members.Any(member => member is GlobalStatementSyntax));
        var output = topLevel ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        return CSharpCompilation.Create("EditBearAnalysis", trees, references, new CSharpCompilationOptions(output, allowUnsafe: true));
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
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "ImplicitUsings")
            {
                return reader.ReadElementContentAsString().Trim().ToLowerInvariant() is "enable" or "true";
            }
        }

        return false;
    }

    private static bool IsCompilerLibrary(string name)
    {
        return name is "Microsoft.CodeAnalysis.dll" or "Microsoft.CodeAnalysis.CSharp.dll";
    }

    private static IReadOnlyList<MetadataReference> FrameworkReferences(bool usesCompilerApi, out string error)
    {
        error = string.Empty;
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string paths && paths.Length > 0)
        {
            var libraries = paths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Distinct()
                .Where(path => usesCompilerApi || !IsCompilerLibrary(Path.GetFileName(path)))
                .ToList();
            var references = new MetadataReference[libraries.Count];
            var failures = SourceFiles.AnalyzeInParallel(libraries.Count, index =>
            {
                references[index] = MetadataReference.CreateFromFile(libraries[index]);
            });

            if (failures.FirstOrDefault(item => item != null) is { } failure)
            {
                error = $"Search incomplete. {failure.Message}";
                return [];
            }

            return references;
        }

        // Native AOT has no managed runtime assemblies on disk
        using var stream = typeof(SourceCompilation).Assembly.GetManifestResourceStream("metadata.zip");
        if (stream == null)
        {
            return [];
        }

        using var archive = new ZipArchive(stream);
        return archive.Entries
            .Where(entry => usesCompilerApi || !IsCompilerLibrary(entry.Name))
            .Select(ReadMetadata)
            .ToList();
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
