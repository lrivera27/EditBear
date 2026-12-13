using System.IO.Compression;
using System.Xml;
using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal static class SourceCompilation
{
    // Inspect source only. Do not run MSBuild, load target assemblies or execute generators
    public static CSharpCompilation? Create(string path, string member, out string error, out string incomplete)
    {
        error = string.Empty;
        incomplete = string.Empty;
        var trees = new List<SyntaxTree>();
        var implicitUsings = false;
        var directory = new DirectoryInfo(path);
        var files = directory.Exists ? SourceFiles.Enumerate(directory, IsInput) : [new FileInfo(path)];
        foreach (var file in files)
        {
            if (file.Extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                implicitUsings |= HasImplicitUsings(file);
                continue;
            }

            var source = SourceFiles.Read(file.FullName);
            if (file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
            {
                if (VisualBasicSource.MayReferenceMethod(source, member))
                {
                    incomplete = $"Review possible VB reference in '{file.FullName}'. Semantic edits require C# callers.";
                }

                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(source, path: file.FullName);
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

        var references = FrameworkReferences().ToList();
        if (references.Count == 0)
        {
            error = "Missing offline framework metadata. Rebuild EditBear with the .NET SDK.";
            return null;
        }

        return CSharpCompilation.Create("EditBearAnalysis", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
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

    private static IEnumerable<MetadataReference> FrameworkReferences()
    {
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string paths && paths.Length > 0)
        {
            foreach (var path in paths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Distinct())
            {
                yield return MetadataReference.CreateFromFile(path);
            }

            yield break;
        }

        // Native AOT has no managed runtime assemblies on disk
        using var stream = typeof(SourceCompilation).Assembly.GetManifestResourceStream("references.zip");
        if (stream == null)
        {
            yield break;
        }

        using var archive = new ZipArchive(stream);
        foreach (var entry in archive.Entries)
        {
            using var source = entry.Open();
            using var image = new MemoryStream((int)entry.Length);
            source.CopyTo(image);
            image.Position = 0;
            yield return MetadataReference.CreateFromStream(image);
        }
    }
}
