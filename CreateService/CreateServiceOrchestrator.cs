using System.Xml;
using System.Xml.Linq;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.CreateService;

internal class CreateServiceOrchestrator(
    PlanClassFilesUseCase planClass,
    PlanFileExtractionUseCase planFiles,
    ApplyFileEditsUseCase apply)
{
    public FileEditResult Orchestrate(CreateServiceRequest request, bool preview)
    {
        try
        {
            var composition = new FileInfo(request.Composition);
            var destination = new FileInfo(request.File);
            if (composition.Directory is not { } root || destination.Directory is not { } folder
                || !composition.Exists || !InProject(root, folder) || !DefaultProject(root))
            {
                return Failure("Use a top-level composition file and a destination in the same default C# SDK project. See create-service --help.");
            }

            var name = Path.GetFileNameWithoutExtension(destination.Name);
            var creation = new CreateClassFilesRequest
            {
                DirectoryPath = folder.FullName,
                Namespace = request.Namespace,
                Classes = new CreateClassesRequest { ClassNames = [name] },
            };
            var generated = planClass.Execute(creation);
            if (generated.Error.Length > 0)
            {
                return Failure(generated.Error);
            }

            var load = RefactorProject.Load(root.FullName, request.References, SourceScope.Project);
            if (load.Project is not { } project)
            {
                return Failure(load.Error);
            }

            if (project.Incomplete.Length > 0 || project.VisualBasicFiles.Count > 0
                || project.Find(composition.FullName) is not { } tree || project.Find(destination.FullName) != null)
            {
                return Failure("Choose an unused C# destination and a complete C# scope without conditional compilation.");
            }

            // One source plan creates the class first and rolls it back if the composition replacement fails
            var files = new FileExtractionRequest
            {
                SourcePath = composition.FullName,
                Names = [name],
                DeclarationKind = "service",
                DestinationSubdirectory = folder.FullName,
            };
            var template = generated.Sources[destination.FullName];
            var plan = planFiles.Execute(files, source => Wire(project, tree, request, template, source));
            return apply.Execute([plan], preview);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException)
        {
            return Failure($"Cannot create the service. {error.Message}");
        }
    }

    private static bool InProject(DirectoryInfo root, DirectoryInfo folder)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (var current = folder; current != null; current = current.Parent)
        {
            if (current.FullName.Equals(root.FullName, comparison))
            {
                return !root.Attributes.HasFlag(FileAttributes.ReparsePoint);
            }

            if (current.Name.StartsWith('.') || current.Name.ToLowerInvariant() is "bin" or "obj" or "node_modules"
                || current.LinkTarget != null || current.Exists && (current.Attributes.HasFlag(FileAttributes.ReparsePoint)
                    || current.EnumerateFiles("*.csproj").Any() || current.EnumerateFileSystemInfos(".git").Any()))
            {
                return false;
            }
        }

        return false;
    }

    private static bool DefaultProject(DirectoryInfo root)
    {
        var projects = root.GetFiles("*.csproj");
        if (projects is not [var file])
        {
            return false;
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = file.OpenRead();
        using var reader = XmlReader.Create(stream, settings);
        var project = XElement.Load(reader);
        if (project.Name != "Project" || (string?)project.Attribute("Sdk") != "Microsoft.NET.Sdk"
            || project.Descendants().Any(item => item.Attribute("Condition") != null))
        {
            return false;
        }

        var output = project.Elements("PropertyGroup").Elements("OutputType").ToList();
        if (output is not [var type] || !type.Value.Equals("Exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var frameworks = project.Elements("ItemGroup").Elements("FrameworkReference").ToList();
        return frameworks is [var framework] && (string?)framework.Attribute("Include") == "Microsoft.AspNetCore.App"
            && project.Descendants().All(item => item.Name.LocalName is "ItemGroup" or "FrameworkReference"
                or "PropertyGroup" or "TargetFramework" or "OutputType" or "Nullable" or "ImplicitUsings");
    }

    private static SourceEditContent Wire(
        RefactorProject project,
        SyntaxTree tree,
        CreateServiceRequest request,
        string template,
        string source)
    {
        if (tree.GetText().ToString() != source)
        {
            return new SourceEditContent { Error = "Composition file changed during lookup." };
        }

        var model = project.Snapshot.GetSemanticModel(tree);
        var name = Path.GetFileNameWithoutExtension(request.File);
        var qualified = request.Namespace + "." + name;
        var compilation = project.Snapshot.Compilation;
        if (compilation.GetTypeByMetadataName(qualified) != null || compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            return new SourceEditContent { Error = "Choose a new service and a clean compilation. Supply trusted DI assemblies with --reference." };
        }

        var registration = ServiceRegistration.Find(model, request.Example, request.Dependencies);
        if (registration == null)
        {
            return new SourceEditContent { Error = "Choose a unique top-level concrete DI example and directly registered public dependencies. See create-service --help." };
        }

        var newline = FileContent.GetLineBreak(source);
        var generated = template.ReplaceLineEndings(newline);
        foreach (var dependency in request.Dependencies)
        {
            var syntax = SyntaxFactory.ParseCompilationUnit(generated);
            var target = syntax.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
            var simpleName = dependency.Split('.')[^1];
            var parameter = CSharpMembers.DependencyParameter(simpleName);
            var added = CSharpMembers.InsertDependency(generated, target, "global::" + dependency, parameter, newline);
            if (added.Error.Length > 0)
            {
                return added;
            }

            generated = added.RemainingSource;
        }

        var updated = registration.Insert(source, qualified, newline);
        var path = Path.GetFullPath(request.File);
        var service = CSharpSyntaxTree.ParseText(generated, path: path);
        var composition = CSharpSyntaxTree.ParseText(updated, path: tree.FilePath);
        var final = compilation.ReplaceSyntaxTree(tree, composition).AddSyntaxTrees(service);
        var error = final.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            return new SourceEditContent { Error = $"Cannot compile proposed service. {error}" };
        }

        var after = final.GetSemanticModel(composition);
        var actual = ServiceRegistration.Find(after, qualified, request.Dependencies);
        if (actual == null || actual.Lifetime != registration.Lifetime)
        {
            return new SourceEditContent { Error = "Cannot verify the new registration." };
        }

        var content = new SourceEditContent { RemainingSource = updated };
        content.Sources.Add(name, generated);
        return content;
    }

    private static FileEditResult Failure(string error)
    {
        return new FileEditResult { Error = error };
    }
}
