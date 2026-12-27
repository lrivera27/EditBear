using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveRefactoringScopeUseCase : IUseCase<ResolveRefactoringScopeRequest, List<RenameProject>>
{
    private const string Conditional = "Review conditional compilation before refactoring.";

    public Result<List<RenameProject>> Execute(ResolveRefactoringScopeRequest request)
    {
        // Keep the ordinary folder scope unless the whole batch renames source enum members
        var sources = request.Sources;
        var owners = EnumDeclarations(sources, request.Steps);

        if (owners.Count == 0)
            return FolderScope(sources.Project);

        try
        {
            // Reject overlapping or inherited source ownership before pruning callers
            var layout = ValidateLayout(sources);

            if (layout != null)
                return new Result<List<RenameProject>>.Failure(layout);

            // Associate each input tree with the nearest project inside this checkout
            var grouped = GroupSources(sources);

            if (grouped == null)
                return FolderScope(sources.Project);

            // Validate reference paths before filtering out unrelated projects
            var read = ReadProjects(grouped);

            if (read is not Result<List<RenameProject>>.Success { Value: var projects })
                return read;

            // Follow project references back to every caller and include their dependencies
            var selected = SelectProjects(projects, owners);

            // Keep project checks and error reporting in dependency order
            return Order(selected);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return new Result<List<RenameProject>>.Failure(exception.Message);
        }
    }

    private HashSet<SyntaxTree> EnumDeclarations(LoadRefactoringResult sources, List<List<string>> steps)
    {
        if (sources.ProjectPaths.Count < 2)
            return [];

        var trees = new HashSet<SyntaxTree>();
        var project = sources.Project;

        foreach (var step in steps)
        {
            if (step is not ["rename", var selector, _, ..] || selector.Contains('('))
                return [];

            var dot = selector.LastIndexOf('.');

            if (dot < 1 || project.Owners(selector).Count > 0)
                return [];

            var owner = selector[..dot];

            if (project.Owners(owner) is not [{ TypeKind: TypeKind.Enum } type])
                return [];

            if (type.DeclaringSyntaxReferences is not [var declaration])
                return [];

            trees.Add(declaration.SyntaxTree);
        }

        return trees;
    }

    private Result<List<RenameProject>> FolderScope(RefactoringProject project)
    {
        if (project.Trees.Any(HasConditionalCode))
            return new Result<List<RenameProject>>.Failure(Conditional);

        return new Result<List<RenameProject>>.Success([]);
    }

    private bool HasConditionalCode(SyntaxTree tree)
    {
        var root = tree.GetRoot();

        if (!root.ContainsDirectives)
            return false;

        return root
            .DescendantTrivia(node => node.ContainsDirectives)
            .Any(trivia => trivia.GetStructure() is IfDirectiveTriviaSyntax);
    }

    private string? ValidateLayout(LoadRefactoringResult sources)
    {
        var root = Path.TrimEndingDirectorySeparator(sources.Project.Root);
        var folders = sources.ProjectPaths
            .Select(Path.GetDirectoryName)
            .OfType<string>()
            .ToHashSet(SourcePaths.Comparer);

        if (folders.Count != sources.ProjectPaths.Count)
            return $"Expected one C# project per directory under {root}.";

        var ancestors = folders
            .SelectMany(folder => Parents(folder, root))
            .ToHashSet(SourcePaths.Comparer);
        var nested = ancestors.FirstOrDefault(folders.Contains);

        if (nested != null)
            return $"Nested projects may share source files under {nested}.";

        foreach (var path in folders.Concat(ancestors))
        {
            var inherited = InheritedItems(path);

            if (inherited != null)
                return $"Cannot verify inherited project items in {inherited}.";
        }

        return null;
    }

    private IEnumerable<string> Parents(string folder, string root)
    {
        var current = folder;

        while (!SourcePaths.Comparer.Equals(current, root))
        {
            current = Path.GetDirectoryName(current);

            if (current == null)
                yield break;

            yield return current;
        }
    }

    private string? InheritedItems(string folder)
    {
        foreach (var file in new List<string> { "Directory.Build.props", "Directory.Build.targets" })
        {
            var path = Path.Combine(folder, file);

            if (!File.Exists(path))
                continue;

            var settings = XDocument.Load(path);
            var inherited = settings
                .Descendants()
                .Any(element => element.Name.LocalName.ToLowerInvariant() is
                    "projectreference" or "using" or "implicitusings" or "disabletransitiveprojectreferences");

            if (inherited || CustomItems(settings))
                return path;
        }

        return null;
    }

    private Dictionary<string, List<SyntaxTree>>? GroupSources(LoadRefactoringResult sources)
    {
        var paths = new Dictionary<string, string>(SourcePaths.Comparer);
        var groups = new Dictionary<string, List<SyntaxTree>>(SourcePaths.Comparer);

        foreach (var path in sources.ProjectPaths)
        {
            var directory = Path.GetDirectoryName(path);

            if (directory == null || !paths.TryAdd(directory, path))
                return null;

            groups.Add(path, []);
        }

        foreach (var tree in sources.Project.Trees)
        {
            if (tree.FilePath.Length == 0)
                continue;

            var folder = ProjectDirectory(tree.FilePath, paths);

            // Loose files can contain callers that a project-only walk would miss
            if (folder == null)
                return null;

            groups[paths[folder]].Add(tree);
        }

        return groups;
    }

    private string? ProjectDirectory(string source, Dictionary<string, string> projects)
    {
        var directory = Path.GetDirectoryName(source);

        while (directory != null && !projects.ContainsKey(directory))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory;
    }

    private Result<List<RenameProject>> ReadProjects(Dictionary<string, List<SyntaxTree>> grouped)
    {
        var projects = new List<RenameProject>();

        foreach (var group in grouped)
        {
            var path = group.Key;
            var directory = Path.GetDirectoryName(path);

            if (directory == null)
                return new Result<List<RenameProject>>.Failure($"Missing project directory for {path}.");

            var document = XDocument.Load(path);

            if (CustomItems(document))
                return new Result<List<RenameProject>>.Failure($"Cannot verify source ownership in {path}. Use default C# compile items.");

            var references = References(document, directory);

            if (references == null)
                return new Result<List<RenameProject>>.Failure($"Expected unconditional literal C# project references in {path}.");

            var packages = document
                .Descendants("PackageReference")
                .Any();
            var project = new RenameProject
            {
                Path = path,
                Settings = document,
                Trees = group.Value,
                References = references,
                RequiresPackages = packages
            };
            projects.Add(project);
        }

        return new Result<List<RenameProject>>.Success(projects);
    }

    private bool CustomItems(XDocument document)
    {
        return document
            .Descendants()
            .Any(element => element.Name.LocalName.ToLowerInvariant() switch
            {
                "compile" or "import" or "reference" or "defaultitemexcludes" or "defaultitemexcludesinprojectfolder" => true,
                "disabletransitiveprojectreferences" => !element.Value.Equals("false", StringComparison.OrdinalIgnoreCase),
                "enabledefaultcompileitems" or "enabledefaultitems" => !element.Value.Equals("true", StringComparison.OrdinalIgnoreCase),
                _ => false
            });
    }

    private List<string>? References(XDocument document, string directory)
    {
        var references = new List<string>();
        var declared = document
            .Descendants()
            .Where(element => element.Name.LocalName.Equals("ProjectReference", StringComparison.OrdinalIgnoreCase));

        foreach (var reference in declared)
        {
            var conditional = reference
                .AncestorsAndSelf()
                .SelectMany(element => element.Attributes())
                .Any(attribute => attribute.Name.LocalName.Equals("Condition", StringComparison.OrdinalIgnoreCase));
            var attributes = reference
                .Attributes()
                .Count();

            if (conditional || reference.HasElements || attributes != 1)
                return null;

            var include = (string?)reference.Attribute("Include");
            var path = SourcePaths.ProjectPath(include, directory);

            if (path == null || !File.Exists(path) || new FileInfo(path).LinkTarget != null)
                return null;

            references.Add(path);
        }

        return references;
    }

    private List<RenameProject> SelectProjects(List<RenameProject> projects, HashSet<SyntaxTree> declarations)
    {
        var owners = projects
            .Where(project => project.Trees.Any(declarations.Contains))
            .Select(project => project.Path)
            .ToHashSet(SourcePaths.Comparer);
        var edges = projects
            .SelectMany(project => project.References.Select(path => new { Library = path, Caller = project.Path }))
            .ToList();
        var callers = edges.ToLookup(edge => edge.Library, edge => edge.Caller, SourcePaths.Comparer);
        var selected = Closure(owners, callers);
        var dependencies = edges.ToLookup(edge => edge.Caller, edge => edge.Library, SourcePaths.Comparer);
        var required = Closure(selected, dependencies);

        return projects
            .Where(project => required.Contains(project.Path))
            .ToList();
    }

    private HashSet<string> Closure(HashSet<string> roots, ILookup<string, string> edges)
    {
        var paths = new HashSet<string>(roots, SourcePaths.Comparer);
        var pending = new Queue<string>(roots);

        while (pending.TryDequeue(out var path))
        {
            var added = edges[path]
                .Except(paths, SourcePaths.Comparer)
                .ToList();
            paths.UnionWith(added);

            foreach (var adjacent in added)
            {
                pending.Enqueue(adjacent);
            }
        }

        return paths;
    }

    private Result<List<RenameProject>> Order(List<RenameProject> projects)
    {
        var done = new HashSet<string>(SourcePaths.Comparer);
        var ordered = new List<RenameProject>();

        while (ordered.Count < projects.Count)
        {
            var next = projects.FirstOrDefault(project => !done.Contains(project.Path) && project.References.All(done.Contains));

            if (next == null)
                return new Result<List<RenameProject>>.Failure("Include every referenced project under --root and check for cycles.");

            done.Add(next.Path);
            ordered.Add(next);
        }

        return new Result<List<RenameProject>>.Success(ordered);
    }
}
