using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class CreateServiceUseCase(
    GenerationCompilation project,
    GenerationRules rules,
    RegistrationReader reader,
    ServiceBuilder builder)
{
    public Result<GenerationPlan> Execute(List<string> args)
    {
        var plan = new GenerationPlan();

        try
        {
            var error = Plan(args, plan);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> args, GenerationPlan plan)
    {
        if (args.Count < 7 || args[2] != "--like" || !args[0].EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !rules.NamespaceName(args[1]) || !rules.NamespaceName(args[4]))
        {
            return "Usage: create-service Service.cs Namespace --like Program.cs Example --inject Dependencies";
        }

        var name = Path.GetFileNameWithoutExtension(args[0]);
        var destination = Path.GetRelativePath(Environment.CurrentDirectory, args[0]);
        if (!rules.ClassName(name) || Path.IsPathRooted(destination) || destination.StartsWith('.')
            || destination.Split(Path.DirectorySeparatorChar).Any(x => x is "bin" or "obj"))
        {
            return "Choose a new class name within the project.";
        }

        var files = Directory.GetFiles(".", "*.csproj");
        if (files.Length != 1)
        {
            return "Expected one project in the current directory.";
        }

        var settings = XElement.Load(files[0]);
        var web = (string?)settings.Attribute("Sdk") == "Microsoft.NET.Sdk.Web";
        if (!Supported(settings, web))
        {
            return "Expected a default net10.0 SDK project.";
        }

        var implicitUsings = settings.Descendants("ImplicitUsings").Any(x => x.Value == "enable");
        var compilation = project.Load(true, web, implicitUsings);
        var path = Path.GetFullPath(args[3]);
        var tree = compilation.SyntaxTrees.FirstOrDefault(x => x.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (tree == null)
        {
            return "Composition source missing.";
        }

        var model = compilation.GetSemanticModel(tree);
        var registrations = reader.Read(model, web);
        var example = registrations.FirstOrDefault(x => x.Service == args[4]);
        if (example == null || HasConflict(compilation, name))
        {
            return "Expected one direct registration and an unused class name.";
        }

        var failure = args[5] switch
        {
            "--inject" when !web => Concrete(args, registrations, example, plan),
            "--interface" when args.Count == 9 && args[7] == "--into" => Interface(args, registrations, example, compilation, plan),
            _ => "Expected --inject dependencies or --interface Name --into Consumer."
        };
        if (failure != null)
        {
            return failure;
        }

        plan.Action = $"created service {name}";
        return project.Check(compilation, plan);
    }

    private bool Supported(XElement projectFile, bool web)
    {
        if (projectFile.Name != "Project" || projectFile.Attributes().Count() != 1
            || projectFile.Descendants("TargetFramework").Select(x => x.Value).ToList() is not ["net10.0"]
            || projectFile.Descendants().Any(x => x.Name.LocalName is not ("PropertyGroup" or "TargetFramework"
                or "ImplicitUsings" or "Nullable" or "OutputType" or "ItemGroup" or "FrameworkReference")
                || x.HasAttributes && x.Name != "FrameworkReference"))
        {
            return false;
        }

        var framework = projectFile.Descendants("FrameworkReference").ToList();
        if (web)
        {
            return framework.Count == 0;
        }

        return (string?)projectFile.Attribute("Sdk") == "Microsoft.NET.Sdk"
            && framework is [var reference] && reference.Attributes().Count() == 1
            && (string?)reference.Attribute("Include") == "Microsoft.AspNetCore.App";
    }

    private bool HasConflict(CSharpCompilation compilation, string name) =>
        compilation.SyntaxTrees.Any(x => x.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Any(t => t.Identifier.ValueText == name));

    private string? Concrete(
        List<string> args,
        List<ServiceRegistration> registrations,
        ServiceRegistration example,
        GenerationPlan plan)
    {
        var dependencies = args[6..];
        if (example.Implementation != example.Service || dependencies.Distinct().Count() != dependencies.Count
            || dependencies.Any(type => !registrations.Any(x => x.Service == type && x.Implementation == type)))
        {
            return "Use distinct registered concrete dependencies.";
        }

        var name = Path.GetFileNameWithoutExtension(args[0]);
        var registration = builder.Register(example, $"global::{args[1]}.{name}");
        plan.Changes.Add(registration);
        var text = builder.ClassText(args[1], name, dependencies);
        AddSource(plan, args[0], text);
        return null;
    }

    private string? Interface(
        List<string> args,
        List<ServiceRegistration> registrations,
        ServiceRegistration example,
        CSharpCompilation compilation,
        GenerationPlan plan)
    {
        var name = Path.GetFileNameWithoutExtension(args[0]);
        var scope = args[1];
        var contract = args[6];
        var consumer = args[8];
        if (example.Service == example.Implementation || !rules.ClassName(contract) || HasConflict(compilation, contract)
            || !registrations.Any(x => x.Service == consumer && x.Implementation == consumer && x.Lifetime == example.Lifetime))
        {
            return "Expected a fresh interface and a registered consumer with the same lifetime.";
        }

        var type = compilation.GetTypeByMetadataName(consumer);
        if (type?.DeclaringSyntaxReferences is not [var reference] || reference.GetSyntax() is not ClassDeclarationSyntax target
            || target.Modifiers.Any(SyntaxKind.PartialKeyword) || target.SyntaxTree == example.Statement.SyntaxTree
            || target.ParameterList != null || target.Members.OfType<ConstructorDeclarationSyntax>().Any())
        {
            return "Choose a nonpartial consumer with an implicit parameterless constructor in a separate file.";
        }

        var registration = builder.Register(example, $"global::{scope}.{contract}, global::{scope}.{name}");
        plan.Changes.Add(registration);
        var directory = Path.GetDirectoryName(args[0]) ?? "";
        var interfacePath = Path.Combine(directory, contract + ".cs");
        AddSource(plan, interfacePath, $"namespace {scope};\n\npublic interface {contract}\n{{\n}}\n");
        AddSource(plan, args[0], $"namespace {scope};\n\npublic class {name} : {contract}\n{{\n}}\n");
        var injection = builder.Inject(target, $"{scope}.{contract}");
        plan.Changes.Add(injection);
        return null;
    }

    private void AddSource(GenerationPlan plan, string path, string text)
    {
        var registration = plan.Changes[0];
        var newline = rules.Newline(registration.Text);
        var source = text.ReplaceLineEndings(newline);
        plan.Changes.Add(new SourceChange { Path = path, Text = source, EncodingSource = registration.Path });
    }
}
