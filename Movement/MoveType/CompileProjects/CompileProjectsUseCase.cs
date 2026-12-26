using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class CompileProjectsUseCase(MovementCompiler compiler)
    : IUseCase<List<MovementProject>, Dictionary<MovementProject, CSharpCompilation>>
{
    private const string ImplicitImports = "global using System; global using System.Collections.Generic; " +
        "global using System.IO; global using System.Linq; global using System.Net.Http; " +
        "global using System.Threading; global using System.Threading.Tasks;";

    public Result<Dictionary<MovementProject, CSharpCompilation>> Execute(List<MovementProject> projects)
    {
        // Resolve every reference before checking for dependency cycles
        var references = new Dictionary<MovementProject, List<MovementProject>>();

        foreach (var project in projects)
        {
            var linked = ResolveReferences(project, projects);

            if (linked is not Result<List<MovementProject>>.Success { Value: var dependencies })
                return linked.PropagateFailure<Dictionary<MovementProject, CSharpCompilation>>();

            references.Add(project, dependencies);
        }

        // Determine the full transitive references in compilation order
        var ordered = OrderProjects(references);

        if (ordered == null)
            return new Result<Dictionary<MovementProject, CSharpCompilation>>.Failure("Detected project reference cycle.");

        // Compile against the in-memory results of earlier projects
        var compiled = new Dictionary<MovementProject, CSharpCompilation>();

        foreach (var entry in ordered)
        {
            var result = Compile(entry.Key, entry.Value, compiled);

            if (result is not Result<CSharpCompilation>.Success { Value: var compilation })
                return result.PropagateFailure<Dictionary<MovementProject, CSharpCompilation>>();

            compiled.Add(entry.Key, compilation);
        }

        // Restore argument order for source analysis and diagnostics
        var resultByProject = projects.ToDictionary(project => project, project => compiled[project]);

        return new Result<Dictionary<MovementProject, CSharpCompilation>>.Success(resultByProject);
    }

    private Result<List<MovementProject>> ResolveReferences(MovementProject project, List<MovementProject> projects)
    {
        var dependencies = new List<MovementProject>();

        foreach (var element in project.Root.Descendants("ProjectReference"))
        {
            var include = element.Attribute("Include")?.Value.Replace('\\', Path.DirectorySeparatorChar);

            if (string.IsNullOrWhiteSpace(include) || Path.IsPathRooted(include))
                return new Result<List<MovementProject>>.Failure("Missing relative project reference.");

            var full = Path.GetFullPath(include, project.DirectoryName);
            var dependency = projects.Find(item => SourcePaths.Comparer.Equals(item.FileName, full));

            if (dependency == null)
                return new Result<List<MovementProject>>.Failure($"Missing project '{include}'.");

            if (dependencies.Contains(dependency))
                return new Result<List<MovementProject>>.Failure($"Found duplicate reference '{include}'.");

            dependencies.Add(dependency);
        }

        return new Result<List<MovementProject>>.Success(dependencies);
    }

    private Dictionary<MovementProject, HashSet<MovementProject>>? OrderProjects(
        Dictionary<MovementProject, List<MovementProject>> references)
    {
        var pending = references.Keys.ToList();
        var ordered = new Dictionary<MovementProject, HashSet<MovementProject>>();

        while (pending.Count != 0)
        {
            var next = pending.Find(project => references[project].All(ordered.ContainsKey));

            if (next == null)
                return null;

            var direct = references[next];
            var transitive = direct.SelectMany(item => ordered[item]);
            var closure = direct
                .Concat(transitive)
                .ToHashSet();
            ordered.Add(next, closure);
            pending.Remove(next);
        }

        return ordered;
    }

    private Result<CSharpCompilation> Compile(
        MovementProject project,
        HashSet<MovementProject> dependencies,
        Dictionary<MovementProject, CSharpCompilation> compiled)
    {
        var references = dependencies.Select(item => compiled[item].ToMetadataReference());
        var trees = project.Trees.Values.ToList();
        var implicitUsings = project.Root
            .Descendants("ImplicitUsings")
            .LastOrDefault()?.Value;

        if (implicitUsings is "true" or "enable")
        {
            var imports = CSharpSyntaxTree.ParseText(ImplicitImports);
            trees.Add(imports);
        }

        try
        {
            var compilation = compiler.Compile(project.Name, trees, references);
            var error = compilation.FirstError();

            return Result<CSharpCompilation>.FromValidation(compilation, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException or BadImageFormatException)
        {
            return new Result<CSharpCompilation>.Failure(exception.Message);
        }
    }
}
