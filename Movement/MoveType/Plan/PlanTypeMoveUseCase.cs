using System.Xml.Linq;
using EditBear.Writing;

namespace EditBear.Movement;

public class PlanTypeMoveUseCase : IUseCase<PlanTypeMoveRequest, PlanTypeMoveResult>
{
    public Result<PlanTypeMoveResult> Execute(PlanTypeMoveRequest request)
    {
        // Find the rewritten class before deciding which references each project needs
        var sources = request.Sources.Values
            .SelectMany(group => group)
            .ToList();
        var moving = sources
            .Where(source => source.Moving)
            .ToList();

        if (moving is not [var moved])
            return new Result<PlanTypeMoveResult>.Failure("Expected one source for the type move.");

        // Check dependencies against the final membership of each project in argument order
        var projects = new List<MovementProject>();
        var projectChanges = new List<SourceChange>();

        foreach (var entry in request.Sources)
        {
            var updated = UpdateProject(entry.Key, entry.Value, request, moved);
            projects.Add(updated);
            var change = ProjectChange(entry.Key, updated.Root);

            if (change != null)
                projectChanges.Add(change);
        }

        // Plan source changes before project files and remove the original last
        var changes = sources
            .Select(source => source.Change)
            .OfType<SourceChange>()
            .Concat(projectChanges)
            .ToList();
        var plan = new MovementPlan { Changes = changes, Removals = [request.Removal] };

        // Preserve the expected bindings at each source's final path
        var bindings = sources.ToDictionary(source => source.Tree.FilePath, source => source.ExpectedBindings, SourcePaths.Comparer);
        var result = new PlanTypeMoveResult { Projects = projects, ExpectedBindings = bindings, Plan = plan };

        return new Result<PlanTypeMoveResult>.Success(result);
    }

    private MovementProject UpdateProject(
        MovementProject project,
        List<RewrittenSource> sources,
        PlanTypeMoveRequest request,
        RewrittenSource moved)
    {
        var files = sources
            .Where(source => !source.Moving)
            .ToList();
        var hasCallers = files.Any(source => source.UsesTarget);
        var dependencies = new List<MovementProject>();

        if (project == request.Destination)
        {
            files.Add(moved);
            var required = request.Sources.Keys.Where(candidate => moved.Dependencies.Contains(candidate.Name));
            dependencies.AddRange(required);
        }

        if (hasCallers)
            dependencies.Add(request.Destination);

        // The moved class can still use a type defined in its original project
        var needsOrigin = files.Any(source => source.Dependencies.Contains(request.Origin.Name));
        var obsolete = hasCallers && !needsOrigin ? request.Origin : null;
        var root = UpdateReferences(project, dependencies, obsolete);
        var trees = files.ToDictionary(source => source.Tree.FilePath, source => source.Tree, SourcePaths.Comparer);

        return new MovementProject
        {
            Name = project.Name,
            DirectoryName = project.DirectoryName,
            FileName = project.FileName,
            Root = root,
            Original = project.Original,
            Trees = trees
        };
    }

    private XElement UpdateReferences(
        MovementProject project,
        List<MovementProject> dependencies,
        MovementProject? obsolete)
    {
        var root = new XElement(project.Root);

        foreach (var dependency in dependencies)
        {
            if (dependency == project || Reference(root, project, dependency) != null)
                continue;

            var group = root.Element("ItemGroup");

            if (group == null)
            {
                group = new XElement("ItemGroup");
                root.Add(group);
            }

            var relative = Path.GetRelativePath(project.DirectoryName, dependency.FileName);
            var include = new XAttribute("Include", relative);
            var element = new XElement("ProjectReference", include);
            group.Add(element);
        }

        if (obsolete != null)
            Reference(root, project, obsolete)?.Remove();

        return root;
    }

    private XElement? Reference(XElement root, MovementProject project, MovementProject dependency)
    {
        return root
            .Descendants("ProjectReference")
            .FirstOrDefault(element =>
            {
                var include = element.Attribute("Include")?.Value.Replace('\\', Path.DirectorySeparatorChar);

                if (include == null)
                    return false;

                var path = Path.GetFullPath(include, project.DirectoryName);

                return SourcePaths.Comparer.Equals(path, dependency.FileName);
            });
    }

    private SourceChange? ProjectChange(MovementProject project, XElement root)
    {
        if (XNode.DeepEquals(project.Root, root))
            return null;

        var original = project.Original;
        var first = original.IndexOf("<Project", StringComparison.Ordinal);
        var last = original.LastIndexOf("</Project>", StringComparison.Ordinal);
        var newline = original.Contains("\r\n") ? "\r\n" : "\n";
        var body = root
            .ToString(SaveOptions.DisableFormatting)
            .ReplaceLineEndings(newline);
        var text = original[..first] + body + original[(last + "</Project>".Length)..];

        if (original == text)
            return null;

        return new SourceChange { Path = project.FileName, Original = original, Text = text };
    }
}
