using System.Xml;
using EditBear.FileEdits;
using EditBear.ManageFiles;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.MoveType;

internal class MoveTypeUseCase(ApplyFileEditsUseCase apply)
{
    public FileEditResult Execute(string source, string destination, string target, List<string> paths, bool preview)
    {
        try
        {
            var sourcePath = source.Replace('\\', '/');
            var destinationPath = destination.Replace('\\', '/');
            var move = FileRemovalPlanner.PlanFile(sourcePath, destinationPath);
            if (move.Error.Length > 0)
            {
                return Failure(move.Error);
            }

            var projects = new List<MoveProject>();
            var error = MoveProject.Load(paths, projects);
            if (error.Length > 0)
            {
                return Failure(error);
            }

            var path = move.Destinations.Single();
            var from = projects.Find(project => project.Owns(move.SourcePath));
            var to = projects.Find(project => project.Owns(path));
            if (from == null || to == null || from == to || !ValidDestination(to, path))
            {
                return Failure("Choose separate listed projects and a new default C# destination.");
            }

            var tree = from.Compilation.SyntaxTrees.FirstOrDefault(item => MoveProject.PathsEqual(item.FilePath, move.SourcePath));
            if (tree == null || tree.GetCompilationUnitRoot() is not
                { AttributeLists.Count: 0, Members: [BaseNamespaceDeclarationSyntax { Members: [ClassDeclarationSyntax type] }] }
                || type.Modifiers.Any(SyntaxKind.PartialKeyword)
                || from.Compilation.GetSemanticModel(tree).GetDeclaredSymbol(type) is not
                    { DeclaredAccessibility: Accessibility.Public } symbol)
            {
                return Failure("Choose one public non-partial top-level class alone in a named namespace.");
            }

            var fullName = target + "." + symbol.MetadataName;
            foreach (var project in projects)
            {
                var collision = project.Compilation.Assembly.GetTypeByMetadataName(fullName);
                if (collision != null && !SymbolEqualityComparer.Default.Equals(collision, symbol))
                {
                    return Failure($"Type '{fullName}' already exists.");
                }
            }

            var rewrite = new TypeMove(projects, from, to, symbol, target);
            var plans = new List<PlannedSourceEdit> { move };
            error = rewrite.Plan(tree, move, plans);
            if (error.Length > 0)
            {
                return Failure(error);
            }

            return apply.Execute(plans, preview);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException or BadImageFormatException)
        {
            return Failure($"Cannot verify the move. {error.Message}");
        }
    }

    private static bool ValidDestination(MoveProject project, string path)
    {
        var relative = Path.GetRelativePath(project.DirectoryPath, path);
        foreach (var component in relative.Split(Path.DirectorySeparatorChar))
        {
            if (component.StartsWith('.') || component.EndsWith(' ') || component.EndsWith('.')
                || component.ToLowerInvariant() is "bin" or "obj" or "node_modules")
            {
                return false;
            }
        }

        return !project.Compilation.SyntaxTrees.Any(tree => tree.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    private static FileEditResult Failure(string error)
    {
        return new FileEditResult { Error = error };
    }
}
