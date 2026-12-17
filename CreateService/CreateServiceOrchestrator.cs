using System.Diagnostics;
using System.Runtime.InteropServices;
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
    CreateClassesUseCase createClasses,
    PlanClassFilesUseCase planClass,
    PlanFileExtractionUseCase planFiles,
    PlanSourceEditUseCase planSource,
    ApplyFileEditsUseCase apply)
{
    public FileEditResult Orchestrate(CreateServiceRequest request, bool preview)
    {
        try
        {
            var composition = new FileInfo(request.Composition);
            var destination = new FileInfo(request.File);
            if (composition.Directory is not { } root || destination.Directory is not { } folder
                || !composition.Exists || !InProject(root, folder) || !DefaultProject(root, request))
            {
                return Failure("Use a top-level composition file and a destination in the same default C# SDK project. See create-service --help.");
            }

            var name = Path.GetFileNameWithoutExtension(destination.Name);
            List<string> names = [name];
            if (request.Interface is { } contract)
            {
                names.Add(contract);
            }

            var creation = new CreateClassFilesRequest
            {
                DirectoryPath = folder.FullName,
                Namespace = request.Namespace,
                Classes = names.Select(className => new ClassDefinition { Name = className }).ToList(),
            };
            var declarations = createClasses.Execute(creation.Classes);
            if (!declarations.Succeeded)
            {
                return Failure(declarations.Error);
            }

            var generated = planClass.Execute(creation, declarations.Classes);
            if (generated.Error.Length > 0)
            {
                return Failure(generated.Error);
            }

            var references = request.References.Count == 0 ? FrameworkReferences(root, request.Web) : request.References;
            if (references.Count == 0)
            {
                return Failure("Cannot verify a matching ASP.NET Core shared framework. Supply trusted assemblies with --reference. See create-service --help.");
            }

            var load = RefactorProject.Load(root.FullName, references, SourceScope.Project);
            if (load.Project is not { } project)
            {
                return Failure(load.Error);
            }

            if (project.Incomplete.Length > 0 || project.VisualBasicFiles.Count > 0
                || project.Find(composition.FullName) is not { } tree || project.Find(destination.FullName) != null)
            {
                return Failure("Choose an unused C# destination and a complete C# scope without conditional compilation.");
            }

            var consumer = request.Consumer == null ? null : PlanConsumer(project, tree, request);
            if (consumer is { Error.Length: > 0 })
            {
                return Failure(consumer.Error);
            }

            // Create both declarations and verify registration before updating the consumer
            var files = new FileExtractionRequest
            {
                SourcePath = composition.FullName,
                Names = names,
                DeclarationKind = "service",
                DestinationSubdirectory = folder.FullName,
            };
            var template = generated.Sources[destination.FullName];
            var plan = planFiles.Execute(files, source => Wire(project, tree, request, template, source, consumer));
            List<FileEditPlan> ordered = [plan];
            if (consumer != null)
            {
                ordered.Add(consumer);
            }

            return apply.Execute(ordered, preview);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException)
        {
            return Failure($"Cannot create the service. {error.Message}");
        }
    }

    private static List<string> FrameworkReferences(DirectoryInfo project, bool web)
    {
        // Only the sibling of the running shared runtime, never the working directory or another installation
        var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
        if (Environment.Version is not { Major: 10, Minor: 0 } || runtime.Name != Environment.Version.ToString()
            || runtime.Parent is not { Name: "Microsoft.NETCore.App", Parent: { Name: "shared" } shared })
        {
            return [];
        }

        var framework = new DirectoryInfo(Path.Combine(shared.FullName, "Microsoft.AspNetCore.App", runtime.Name));
        var relative = Path.GetRelativePath(project.FullName, framework.FullName);
        if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !framework.Exists)
        {
            return [];
        }

        for (var directory = framework; directory != null; directory = directory.Parent)
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return [];
            }
        }

        var provider = web ? "Microsoft.AspNetCore.dll" : "Microsoft.Extensions.DependencyInjection.dll";
        List<string> files = ["Microsoft.Extensions.DependencyInjection.Abstractions.dll", provider];
        var references = new List<string>();
        foreach (var file in files)
        {
            var path = Path.Combine(framework.FullName, file);
            if (!File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                return [];
            }

            // Assembly versions stay at 10.0.0.0 across patches. The product version includes the patch.
            var info = FileVersionInfo.GetVersionInfo(path);
            if (info.OriginalFilename != file || info.ProductVersion?.Split('+')[0] != runtime.Name)
            {
                return [];
            }

            references.Add(path);
        }

        return references;
    }

    private PlannedSourceEdit PlanConsumer(RefactorProject project, SyntaxTree composition, CreateServiceRequest request)
    {
        var compilation = project.Snapshot.Compilation;
        if (request.Consumer == null || request.Interface == null
            || compilation.GetTypeByMetadataName(request.Consumer) is not
                { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false, ContainingType: null,
                    DeclaredAccessibility: Accessibility.Public, DeclaringSyntaxReferences: [var declaration],
                    InstanceConstructors: [{ DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0 }] }
            || declaration.GetSyntax() is not ClassDeclarationSyntax { BaseList: null, ParameterList: null } target
            || target.Modifiers.Any(SyntaxKind.PartialKeyword) || target.ContainsDirectives
            || declaration.SyntaxTree == composition)
        {
            return new PlannedSourceEdit
            {
                Error = "Choose a public, nonpartial consumer in a separate file with just one public parameterless constructor.",
            };
        }

        var tree = declaration.SyntaxTree;
        var parameter = CSharpMembers.DependencyParameter(request.Interface);
        var type = $"global::{request.Namespace}.{request.Interface}";
        return planSource.Execute(tree.FilePath, source =>
        {
            if (source != tree.GetText().ToString())
            {
                return new SourceEditContent { Error = "Consumer changed during lookup." };
            }

            var newline = FileContent.GetLineBreak(source);
            return CSharpMembers.InsertDependency(source, target, type, parameter, newline);
        });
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

    private static bool DefaultProject(DirectoryInfo root, CreateServiceRequest request)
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
        var sdk = (string?)project.Attribute("Sdk");
        if (project.Name != "Project" || sdk is not ("Microsoft.NET.Sdk" or "Microsoft.NET.Sdk.Web")
            || project.Descendants().Any(item => item.Attribute("Condition") != null))
        {
            return false;
        }

        var properties = project.Elements("PropertyGroup");
        var output = properties.Elements("OutputType").ToList();
        if (sdk == "Microsoft.NET.Sdk.Web")
        {
            var targets = properties.Elements("TargetFramework").ToList();
            var imports = properties.Elements("ImplicitUsings").ToList();
            request.Web = true;
            request.WebImplicitUsings = imports is [var setting] && setting.Value.Trim().ToLowerInvariant() is "enable" or "true";
            return request.Interface != null && targets is [{ Value: "net10.0" }] && imports.Count <= 1
                && (output.Count == 0 || output is [{ Value: "Exe" }])
                && project.Descendants().All(item => item.Name.LocalName is "PropertyGroup"
                    or "TargetFramework" or "OutputType" or "Nullable" or "ImplicitUsings");
        }

        if (request.References.Count == 0 && properties.Elements("TargetFramework").ToList() is not [{ Value: "net10.0" }])
        {
            return false;
        }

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
        string source,
        PlannedSourceEdit? consumer)
    {
        if (tree.GetText().ToString() != source)
        {
            return new SourceEditContent { Error = "Composition file changed during lookup." };
        }

        var name = Path.GetFileNameWithoutExtension(request.File);
        var qualified = request.Namespace + "." + name;
        var contract = request.Interface == null ? null : request.Namespace + "." + request.Interface;
        var compilation = project.Snapshot.Compilation;
        if (request.WebImplicitUsings)
        {
            // The shared source reader supplies only the base SDK imports
            var imports = CSharpSyntaxTree.ParseText("""
                global using Microsoft.AspNetCore.Builder;
                global using Microsoft.Extensions.DependencyInjection;
                """);
            compilation = compilation.AddSyntaxTrees(imports);
        }

        var model = compilation.GetSemanticModel(tree);
        if (compilation.GetTypeByMetadataName(qualified) != null
            || contract != null && compilation.GetTypeByMetadataName(contract) != null
            || compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            var references = request.Web
                ? "Supply the matching ASP.NET Core and DI assemblies with --reference. See create-service --help."
                : "Supply trusted DI assemblies with --reference.";
            return new SourceEditContent { Error = "Choose a new service and a clean compilation. " + references };
        }

        // A new local declaration can silently shadow an imported type in existing code
        if (request.Interface != null && compilation.GetSymbolsWithName(
            item => item == name || item == request.Interface, SymbolFilter.Type).Any())
        {
            return new SourceEditContent { Error = "Choose unused interface and implementation names in this project." };
        }

        var registration = ServiceRegistration.Find(model, request.Example, request);
        if (registration == null)
        {
            if (request.Web)
            {
                return new SourceEditContent { Error = "Use one WebApplication.CreateBuilder(args), direct builder.Services registrations with matching lifetimes, then var app = builder.Build()." };
            }

            var reason = contract == null
                ? "Choose a unique top-level concrete DI example and directly registered public dependencies."
                : "Choose a direct interface registration and a concrete consumer with the same lifetime before BuildServiceProvider.";
            return new SourceEditContent { Error = reason + " See create-service --help." };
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

        var updated = registration.Insert(source, qualified, contract, newline);
        var content = new SourceEditContent { RemainingSource = updated };
        var composition = CSharpSyntaxTree.ParseText(updated, path: tree.FilePath);
        var final = compilation.ReplaceSyntaxTree(tree, composition);
        if (request.Interface is { } interfaceName && consumer != null)
        {
            var declaration = generated.Replace($"class {name}", $"interface {interfaceName}");
            generated = generated.Replace($"class {name}", $"class {name} : {interfaceName}");
            content.Sources.Add(interfaceName, declaration);

            var consumerTree = project.Find(consumer.SourcePath);
            if (consumerTree == null)
            {
                return new SourceEditContent { Error = "Consumer is outside the project." };
            }

            var injected = CSharpSyntaxTree.ParseText(consumer.Content.RemainingSource, path: consumer.SourcePath);
            final = final.ReplaceSyntaxTree(consumerTree, injected);
        }

        content.Sources.Add(name, generated);
        var directory = Path.GetDirectoryName(request.File) ?? string.Empty;
        foreach (var file in content.Sources)
        {
            var path = Path.Combine(directory, file.Key + ".cs");
            var added = CSharpSyntaxTree.ParseText(file.Value, path: path);
            final = final.AddSyntaxTrees(added);
        }

        var error = final.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            return new SourceEditContent { Error = $"Cannot compile proposed service. {error}" };
        }

        var after = final.GetSemanticModel(composition);
        var actual = ServiceRegistration.Find(after, contract ?? qualified, request);
        if (actual == null || actual.Lifetime != registration.Lifetime
            || contract != null && actual.Implementation != qualified)
        {
            return new SourceEditContent { Error = "Cannot verify the new registration." };
        }

        if (request.Consumer is { } client)
        {
            var consumerType = final.GetTypeByMetadataName(client);
            if (consumerType is not { InstanceConstructors: [{ Parameters: [var injected] }] }
                || injected.Type.ToDisplayString() != contract)
            {
                return new SourceEditContent { Error = "Cannot verify the consumer's interface dependency." };
            }
        }

        return content;
    }

    private static FileEditResult Failure(string error)
    {
        return new FileEditResult { Error = error };
    }
}
