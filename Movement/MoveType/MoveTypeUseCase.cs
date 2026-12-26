using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class MoveTypeUseCase(MovementFiles files, MovementCompiler compiler)
{
    public Result<MovementPlan> Execute(List<string> request)
    {
        var plan = new MovementPlan();

        try
        {
            var error = Plan(request, plan);

            return Result<MovementPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> request, MovementPlan plan)
    {
        if (request.Count < 8 || request[3] != "--namespace" || request[5] != "--projects"
            || request[4].Split('.').Any(part => !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None))
        {
            return "Choose a destination namespace and list all projects.";
        }

        var source = Path.GetFullPath(request[1]);
        var target = Path.GetFullPath(request[2]);
        var invalid = files.Validate(request[1]) ?? files.Validate(request[2], create: true);
        if (invalid != null)
        {
            return invalid;
        }

        var removal = files.RemoveAfterWrite(source, plan);
        if (removal != null)
        {
            return removal;
        }

        var graph = new MovementGraph(files, compiler);
        var problem = graph.Load(request[6..]);
        if (problem != null)
        {
            return problem;
        }

        var origin = graph.Projects.Find(project => project.Trees.ContainsKey(source));
        var destination = graph.Projects.Find(project => target.StartsWith(project.DirectoryName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        if (origin == null || destination == null || origin == destination)
        {
            return "Choose separate projects.";
        }

        var tree = origin.Trees[source];
        var root = tree.GetCompilationUnitRoot();
        if (root.Members.Count != 1 || root.Members[0] is not BaseNamespaceDeclarationSyntax space
            || space.Members.Count != 1 || space.Members[0] is not ClassDeclarationSyntax type)
        {
            return "Choose a class alone in a named namespace.";
        }

        if (type.Modifiers.Any(SyntaxKind.PartialKeyword) || !type.Modifiers.Any(SyntaxKind.PublicKeyword))
        {
            return "Choose a public class without partial declarations.";
        }

        var oldName = space.Name.ToString();
        var newName = request[4];
        var className = type.Identifier.ValueText;
        var collision = destination.Trees.Values.SelectMany(item => item.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            .Any(item => item.Identifier.ValueText == className && compiler.NamespaceOf(item) == newName);
        if (collision)
        {
            return $"Class '{className}' already exists.";
        }

        var rewrite = new TypeRewrite(origin, destination, oldName, newName, className, compiler);
        var failed = rewrite.Update(graph, tree, target, plan);
        if (failed != null)
        {
            return failed;
        }

        var diagnostics = graph.Validate();
        if (diagnostics != null)
        {
            return diagnostics;
        }

        plan.Action = "moved 1 class";
        return rewrite.Verify(graph);
    }
}
