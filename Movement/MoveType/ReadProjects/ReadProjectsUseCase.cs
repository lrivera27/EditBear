using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class ReadProjectsUseCase(SourceWriter writer, MovementSources sources) : IUseCase<List<string>, List<MovementProject>>
{
    public Result<List<MovementProject>> Execute(List<string> paths)
    {
        // Load projects in request order so the first invalid input wins
        var projects = new List<MovementProject>();

        foreach (var path in paths)
        {
            var loaded = ReadProject(path, projects);

            if (loaded is not Result<MovementProject>.Success { Value: var project })
                return loaded.PropagateFailure<List<MovementProject>>();

            projects.Add(project);
        }

        return new Result<List<MovementProject>>.Success(projects);
    }

    private Result<MovementProject> ReadProject(string path, List<MovementProject> previous)
    {
        try
        {
            if (!IsProject(path))
                return new Result<MovementProject>.Failure($"Missing or invalid project '{path}'.");

            var full = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(full);
            var name = Path.GetFileNameWithoutExtension(path);

            if (directory == null || AlreadyListed(previous, name, directory))
                return new Result<MovementProject>.Failure("Found duplicate projects.");

            if (HasExternalSettings(directory))
                return new Result<MovementProject>.Failure("Cannot use inherited build settings or links.");

            var text = writer.Read(full);
            var root = XElement.Parse(text, LoadOptions.PreserveWhitespace);

            if (!Supported(root))
                return new Result<MovementProject>.Failure("Choose unconditional net10.0 projects with default items.");

            var files = ReadSources(directory);

            if (files is not Result<Dictionary<string, SyntaxTree>>.Success { Value: var trees })
                return files.PropagateFailure<MovementProject>();

            var project = new MovementProject
            {
                Name = name,
                DirectoryName = directory,
                FileName = full,
                Original = text,
                Root = root,
                Trees = trees
            };

            return new Result<MovementProject>.Success(project);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException or System.Xml.XmlException)
        {
            return new Result<MovementProject>.Failure(exception.Message);
        }
    }

    private bool IsProject(string path)
    {
        if (!path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            return false;

        if (Path.IsPathRooted(path) || !File.Exists(path))
            return false;

        return new FileInfo(path).LinkTarget == null;
    }

    private bool AlreadyListed(List<MovementProject> projects, string name, string directory)
    {
        return projects.Any(project => project.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || project.DirectoryName.Equals(directory, SourcePaths.Comparison));
    }

    private bool HasExternalSettings(string directory)
    {
        for (var folder = new DirectoryInfo(directory); folder != null; folder = folder.Parent)
        {
            var props = Path.Combine(folder.FullName, "Directory.Build.props");
            var targets = Path.Combine(folder.FullName, "Directory.Build.targets");
            var inherited = File.Exists(props) || File.Exists(targets);

            if (inherited || folder.LinkTarget != null)
                return true;
        }

        return false;
    }

    private bool Supported(XElement root)
    {
        if (root.Name != "Project" || root
            .Attributes()
            .Count() != 1)
            return false;

        if (root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk")
            return false;

        var frameworks = root
            .Descendants("TargetFramework")
            .ToList();

        if (frameworks is not [{ Value: "net10.0" }])
            return false;

        return root
            .Elements()
            .All(SupportedGroup);
    }

    private bool SupportedGroup(XElement group)
    {
        if (group.HasAttributes)
            return false;

        var properties = group.Name == "PropertyGroup";

        if (!properties && group.Name != "ItemGroup")
            return false;

        foreach (var item in group.Elements())
        {
            if (item.HasElements)
                return false;

            if (properties && !SupportedProperty(item))
                return false;

            if (!properties && !ProjectReference(item))
                return false;
        }

        return true;
    }

    private bool SupportedProperty(XElement item)
    {
        return !item.HasAttributes && item.Name.LocalName is "TargetFramework" or "IsTestProject" or "Nullable" or "ImplicitUsings";
    }

    private bool ProjectReference(XElement item)
    {
        var attributes = item.Attributes();

        return item.Name == "ProjectReference" && attributes.Count() == 1 && item.Attribute("Include") != null;
    }

    private Result<Dictionary<string, SyntaxTree>> ReadSources(string directory)
    {
        var trees = new Dictionary<string, SyntaxTree>(SourcePaths.Comparer);

        foreach (var file in sources.Scan(directory))
        {
            var tree = sources.Read(file);
            var conditional = tree
                .GetRoot()
                .DescendantTrivia()
                .Any(item => item.GetStructure() is ConditionalDirectiveTriviaSyntax);

            if (conditional)
            {
                return new Result<Dictionary<string, SyntaxTree>>.Failure(
                    "Cannot move types with conditional compilation.");
            }

            trees.Add(file, tree);
        }

        return new Result<Dictionary<string, SyntaxTree>>.Success(trees);
    }
}
