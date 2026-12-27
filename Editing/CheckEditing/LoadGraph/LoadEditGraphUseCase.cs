using System.Xml.Linq;
using EditBear.Writing;

namespace EditBear.Editing;

public class LoadEditGraphUseCase(EditCompilation metadata) : IUseCase<LoadEditGraphRequest, EditProjectGraph>
{
    private const string Invalid = "Could not verify restored inputs. Use --reference Library.dll or see edit --help project-references.";

    public Result<EditProjectGraph> Execute(LoadEditGraphRequest request)
    {
        try
        {
            // Resolve the caller's imports and compiler references
            var project = PrepareSources(request.Project.Sources, request.Libraries);

            // Overlay proposed changes on each dependency in restore order
            var loaded = ReadDependencies(request.Libraries, request.Project.Changes);

            if (loaded is not Result<Dictionary<string, ProjectSources>>.Success { Value: var dependencies })
                return loaded.PropagateFailure<EditProjectGraph>();

            // Preserve each project's own references and the caller's validation mode
            var graph = new EditProjectGraph { Root = project, Libraries = dependencies, Strict = request.Project.Strict };

            return new Result<EditProjectGraph>.Success(graph);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<EditProjectGraph>.Failure(exception.Message);
        }
    }

    private ProjectSources PrepareSources(List<SourceChange> files, ProjectLibraries inputs)
    {
        var sources = SourcesWithImports(files, inputs.Imports);
        var assemblies = metadata.Resolve(sources, inputs);

        return new ProjectSources { Files = sources, Assemblies = assemblies, Dependencies = inputs.Siblings };
    }

    private List<SourceChange> SourcesWithImports(List<SourceChange> sources, List<string> imports)
    {
        if (imports.Count == 0)
            return sources;

        var text = string.Join(Environment.NewLine, imports);
        var generated = new SourceChange { Path = "Imports.g.cs", Original = text, Text = text };

        return [.. sources, generated];
    }

    private Result<Dictionary<string, ProjectSources>> ReadDependencies(ProjectLibraries inputs, List<SourceChange> changes)
    {
        var dependencies = new Dictionary<string, ProjectSources>(SourcePaths.Comparer);

        foreach (var path in inputs.Siblings)
        {
            var restored = inputs.RestoredProjects.GetValueOrDefault(path);
            var sources = ReadLibrary(path, inputs.Framework, restored, changes);

            if (sources is not Result<ProjectSources>.Success { Value: var library })
                return sources.PropagateFailure<Dictionary<string, ProjectSources>>();

            dependencies.Add(path, library);
        }

        return new Result<Dictionary<string, ProjectSources>>.Success(dependencies);
    }

    private Result<ProjectSources> ReadLibrary(
        string path,
        string? framework,
        ProjectLibraries? libraries,
        List<SourceChange> changes)
    {
        var settings = File.ReadAllText(path);
        var project = XDocument.Parse(settings);
        var directory = new FileInfo(path).Directory;

        if (directory == null)
            return new Result<ProjectSources>.Failure($"{path}: {Invalid}");

        var checkedInputs = LibraryInputs(project, framework, libraries);

        if (checkedInputs == null)
            return new Result<ProjectSources>.Failure($"{path}: {Invalid}");

        var files = new ProjectFiles().ReadFiles(directory, changes);
        var imports = ProjectFiles.ImplicitUsings(settings);

        if (imports != null)
            files.Add(imports);

        var sources = PrepareSources(files, checkedInputs);

        return new Result<ProjectSources>.Success(sources);
    }

    private ProjectLibraries? LibraryInputs(XDocument project, string? framework, ProjectLibraries? restored)
    {
        var target = project
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;

        if (target == null || target != framework)
            return null;

        var conditional = project
            .Descendants()
            .Attributes("Condition")
            .Any();

        if (conditional)
            return null;

        var output = project
            .Descendants("OutputType")
            .Select(element => element.Value.Trim());

        if (output.Any(kind => !kind.Equals("Library", StringComparison.OrdinalIgnoreCase)))
            return null;

        if (restored != null)
            return restored;

        // Only a framework-only library can be checked without a restore
        var needsRestore = project
            .Descendants()
            .Any(element => element.Name == "ProjectReference" || element.Name == "PackageReference");

        return needsRestore ? null : new ProjectLibraries { Framework = framework };
    }
}
