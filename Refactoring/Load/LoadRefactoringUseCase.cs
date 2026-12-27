using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class LoadRefactoringUseCase(SourceWriter writer, List<string> references) : IUseCase<string, RefactoringProject>
{
    public Result<RefactoringProject> Execute(string directory)
    {
        try
        {
            // Validate explicit assemblies before opening any project sources
            var root = Path.GetFullPath(directory);
            ValidateReferences();

            // Include implicit imports only when one project enables them unconditionally
            var trees = InitialTrees(root);

            var files = new List<SourceChange>();
            var visualBasic = new List<string>();

            // Read C# and VB in source order and stop at the first syntax error
            var paths = Sources(root).Order(StringComparer.OrdinalIgnoreCase);

            foreach (var path in paths)
            {
                var text = writer.Read(path);

                if (path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase))
                {
                    visualBasic.Add(text);

                    continue;
                }

                var tree = CSharpSyntaxTree.ParseText(text, path: path);
                var syntaxError = tree
                    .GetDiagnostics()
                    .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

                if (syntaxError != null)
                    return new Result<RefactoringProject>.Failure($"Fix the C# syntax error first. {syntaxError}");

                files.Add(new SourceChange { Path = path, Original = text, Text = text });
                trees.Add(tree);
            }

            // A single compilation cannot safely represent all conditional branches
            if (trees.Any(HasConditionalCode))
                return new Result<RefactoringProject>.Failure("Review conditional compilation before refactoring. No files written.");

            // Include SDK compiler metadata only for projects using Roslyn
            var compilation = CreateCompilation(trees);
            var project = new RefactoringProject
            {
                Root = root,
                Files = files,
                VisualBasic = visualBasic,
                Compilation = compilation
            };

            return new Result<RefactoringProject>.Success(project);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or BadImageFormatException or NotSupportedException)
        {
            return new Result<RefactoringProject>.Failure(exception.Message);
        }
    }

    private void ValidateReferences()
    {
        foreach (var reference in references)
        {
            AssemblyName.GetAssemblyName(reference);
        }
    }

    private CSharpCompilation CreateCompilation(List<SyntaxTree> trees)
    {
        var platform = new FrameworkReferences();
        var compiler = trees.Any(platform.UsesCompiler);
        var metadata = platform.Load(references, coreOnly: true, includeCompiler: compiler);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);

        return CSharpCompilation.Create("Refactoring", trees, metadata, options);
    }

    private List<SyntaxTree> InitialTrees(string root)
    {
        var projects = Directory.GetFiles(root, "*.csproj");

        if (projects is not [var project] || !ImplicitUsingsEnabled(project))
            return [];

        var imports = CSharpSyntaxTree.ParseText("""
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Threading;
            global using System.Threading.Tasks;
            """);

        return [imports];
    }

    private bool ImplicitUsingsEnabled(string project)
    {
        try
        {
            var document = XDocument.Load(project);

            return document
                .Descendants()
                .Where(element => element.Name.LocalName == "ImplicitUsings")
                .Any(element =>
                {
                    var value = element.Value
                        .Trim()
                        .ToLowerInvariant();
                    var conditional = element
                        .AncestorsAndSelf()
                        .Any(node => node.Attribute("Condition") != null);

                    return value is "enable" or "true" && !conditional;
                });
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private IEnumerable<string> Sources(string root)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            var attributes = File.GetAttributes(path);

            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                continue;

            var directory = attributes.HasFlag(FileAttributes.Directory);

            if (!directory && IsSource(path))
                yield return path;

            if (!directory || SkipDirectory(path))
                continue;

            foreach (var file in Sources(path))
            {
                yield return file;
            }
        }
    }

    private bool IsSource(string path)
    {
        var extension = Path
            .GetExtension(path)
            .ToLowerInvariant();

        return extension is ".cs" or ".vb";
    }

    private bool SkipDirectory(string path)
    {
        var name = Path
            .GetFileName(path)
            .ToLowerInvariant();
        var excluded = name is "obj" or "bin" or ".git" or ".claude" or ".vs" or "node_modules";
        var marker = Path.Combine(path, ".git");

        return excluded || Path.Exists(marker);
    }

    private bool HasConditionalCode(SyntaxTree tree) =>
        tree
            .GetRoot()
            .DescendantTrivia()
            .Any(trivia => trivia.GetStructure() is IfDirectiveTriviaSyntax);
}
