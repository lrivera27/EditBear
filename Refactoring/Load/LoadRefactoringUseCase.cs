using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class LoadRefactoringUseCase(SourceWriter writer)
{
    public Result<RefactoringPlan> Execute(List<string> references, string root, bool apply)
    {
        try
        {
            var directory = Path.GetFullPath(root);

            return Load(references, directory, apply);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or BadImageFormatException or NotSupportedException)
        {
            return new Result<RefactoringPlan>.Failure(exception.Message);
        }
    }

    private Result<RefactoringPlan> Load(List<string> references, string root, bool apply)
    {
        var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location) ?? AppContext.BaseDirectory;
        var metadata = Directory.EnumerateFiles(runtime, "*.dll")
            .Where(path => !path.EndsWith(".Native.dll", StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetFileName(path).StartsWith("System.") || Path.GetFileName(path) is "mscorlib.dll" or "netstandard.dll" or "Microsoft.CSharp.dll")
            .Concat(references).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path)).ToList();
        foreach (var reference in references)
        {
            System.Reflection.AssemblyName.GetAssemblyName(reference);
        }

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var compilation = CSharpCompilation.Create("Refactoring", references: metadata, options: options);
        var plan = new RefactoringPlan { Compilation = compilation, Root = root, Apply = apply };
        var trees = new List<SyntaxTree>();
        var projects = Directory.GetFiles(root, "*.csproj");
        if (projects is [var project] && ImplicitUsingsEnabled(project))
        {
            var imports = CSharpSyntaxTree.ParseText("""
                global using System;
                global using System.Collections.Generic;
                global using System.IO;
                global using System.Linq;
                global using System.Net.Http;
                global using System.Threading;
                global using System.Threading.Tasks;
                """);
            trees.Add(imports);
        }

        foreach (var path in Sources(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var text = writer.Read(path);
            if (path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase))
            {
                plan.VisualBasic.Add(text);
                continue;
            }

            plan.Files.Add(new SourceChange { Path = path, Original = text, Text = text });
            var tree = CSharpSyntaxTree.ParseText(text, path: path);
            var syntaxError = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (syntaxError != null)
            {
                return new Result<RefactoringPlan>.Failure($"Fix the C# syntax error first. {syntaxError}");
            }

            trees.Add(tree);
        }

        plan.Compilation = compilation.AddSyntaxTrees(trees);
        if (trees.Any(t => t.GetRoot().DescendantTrivia().Any(v => v.GetStructure() is Microsoft.CodeAnalysis.CSharp.Syntax.IfDirectiveTriviaSyntax)))
        {
            return new Result<RefactoringPlan>.Failure("Review conditional compilation before refactoring. No files written.");
        }

        return new Result<RefactoringPlan>.Success(plan);
    }

    private bool ImplicitUsingsEnabled(string project)
    {
        try
        {
            var document = System.Xml.Linq.XDocument.Load(project);
            return document.Descendants().Any(element => element.Name.LocalName == "ImplicitUsings" &&
                element.Value.Trim().ToLowerInvariant() is "enable" or "true" &&
                !element.AncestorsAndSelf().Any(node => node.Attribute("Condition") != null));
        }
        catch (System.Xml.XmlException)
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
            {
                continue;
            }

            if (!attributes.HasFlag(FileAttributes.Directory))
            {
                foreach (var file in SourceFile(path))
                {
                    yield return file;
                }
                continue;
            }

            var name = Path.GetFileName(path).ToLowerInvariant();
            var marker = Path.Combine(path, ".git");
            if (name is "obj" or "bin" or ".git" or ".claude" or ".vs" or "node_modules" || Path.Exists(marker))
            {
                continue;
            }

            foreach (var file in Sources(path))
            {
                yield return file;
            }
        }
    }

    private IEnumerable<string> SourceFile(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".vb")
        {
            yield return path;
        }
    }
}
