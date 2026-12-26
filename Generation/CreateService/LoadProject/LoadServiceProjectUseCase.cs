using System.Xml;
using System.Xml.Linq;

namespace EditBear.Generation;

public class LoadServiceProjectUseCase(GenerationCompilation project) : IUseCase<string, LoadServiceProjectResult>
{
    public Result<LoadServiceProjectResult> Execute(string compositionPath)
    {
        try
        {
            // Require one supported SDK project in the working directory
            var files = Directory.GetFiles(".", "*.csproj");

            if (files.Length != 1)
                return new Result<LoadServiceProjectResult>.Failure("Expected one project in the current directory.");

            var settings = XElement.Load(files[0]);
            var web = (string?)settings.Attribute("Sdk") == "Microsoft.NET.Sdk.Web";

            // Exclude custom build settings that the generation compiler cannot model
            if (!Supported(settings, web))
                return new Result<LoadServiceProjectResult>.Failure("Expected a default net10.0 SDK project.");

            // Bind the composition file against the project's framework and implicit usings
            var implicitUsings = settings
                .Descendants("ImplicitUsings")
                .Any(x => x.Value == "enable");
            var compilation = project.Load(true, web, implicitUsings);
            var path = Path.GetFullPath(compositionPath);
            var tree = compilation.SyntaxTrees.FirstOrDefault(x => x.FilePath.Equals(path, SourcePaths.Comparison));

            if (tree == null)
                return new Result<LoadServiceProjectResult>.Failure("Composition source missing.");

            var model = compilation.GetSemanticModel(tree);
            var loaded = new LoadServiceProjectResult { Compilation = compilation, Composition = model, Web = web };

            return new Result<LoadServiceProjectResult>.Success(loaded);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException or XmlException)
        {
            return new Result<LoadServiceProjectResult>.Failure(exception.Message);
        }
    }

    private bool Supported(XElement projectFile, bool web)
    {
        if (projectFile.Name != "Project")
            return false;

        var attributeCount = projectFile
            .Attributes()
            .Count();

        if (attributeCount != 1)
            return false;

        var frameworks = projectFile
            .Descendants("TargetFramework")
            .Select(x => x.Value)
            .ToList();

        if (frameworks is not ["net10.0"])
            return false;

        var supportedSettings = projectFile
            .Descendants()
            .All(SupportedElement);

        if (!supportedSettings)
            return false;

        var references = projectFile
            .Descendants("FrameworkReference")
            .ToList();

        if (web)
            return references.Count == 0;

        if ((string?)projectFile.Attribute("Sdk") != "Microsoft.NET.Sdk")
            return false;

        if (references is not [var reference])
            return false;

        var referenceAttributes = reference
            .Attributes()
            .Count();

        if (referenceAttributes != 1)
            return false;

        return (string?)reference.Attribute("Include") == "Microsoft.AspNetCore.App";
    }

    private bool SupportedElement(XElement element)
    {
        var known = element.Name.LocalName is "PropertyGroup" or "TargetFramework" or "ImplicitUsings"
            or "Nullable" or "OutputType" or "ItemGroup" or "FrameworkReference";

        if (!known)
            return false;

        return !element.HasAttributes || element.Name == "FrameworkReference";
    }
}
