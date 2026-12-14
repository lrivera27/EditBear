using System.Xml;
using System.Xml.Linq;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.MoveMethod;

internal class PlanStaticMoveUseCase
{
    public List<FileEditPlan> Execute(MethodRemovalPlan removal, PlannedSourceEdit insertion)
    {
        try
        {
            var root = Environment.CurrentDirectory;
            var scopeError = CheckProject(root);
            if (scopeError.Length > 0)
            {
                return Failure(scopeError);
            }

            var load = RefactorProject.Load(root, [], SourceScope.Project);
            if (load.Project is not { } project)
            {
                return Failure(load.Error);
            }

            if (project.Incomplete.Length > 0)
            {
                return Failure(project.Incomplete);
            }

            var source = project.Find(removal.Edit.SourcePath);
            var destination = project.Find(insertion.SourcePath);
            if (source == null || destination == null || source == destination || project.VisualBasicFiles.Count > 0)
            {
                return Failure("Choose separate files in one C# project without VB callers. Run from its project folder.");
            }

            if (!MatchesPlan(source, removal.Edit) || !MatchesPlan(destination, insertion))
            {
                return Failure("Source changed during lookup. Check file paths and retry.");
            }

            var original = project.Snapshot;
            var error = original.Compilation.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
            if (error != null)
            {
                return Failure($"Fix the project before moving a method. {error}");
            }

            var method = source.GetRoot().FindNode(removal.Methods[0].Span) as MethodDeclarationSyntax;
            var target = destination.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
                .First(type => type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax);
            if (method?.Parent is not ClassDeclarationSyntax owner
                || method.TypeParameterList != null || method.AttributeLists.Count > 0
                || !IsOrdinary(owner) || !IsOrdinary(target))
            {
                return Failure("Choose a non-generic static method without attributes in ordinary top-level classes without base lists.");
            }

            var move = new StaticMethodMove(original, method, target);
            var moveError = move.Plan(project, insertion.Content.RemainingSource);
            if (moveError.Length > 0)
            {
                return Failure(moveError);
            }

            // Verify the destination first and retain the original until all caller writes succeed
            return project.Plans().OrderBy(plan => plan.SourcePath == destination.FilePath ? 0
                : plan.SourcePath == source.FilePath ? 2 : 1).ToList<FileEditPlan>();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or XmlException)
        {
            return Failure($"Cannot check the move. {error.Message}");
        }
    }

    private static string CheckProject(string root)
    {
        var directory = new DirectoryInfo(root);
        // A project-only scan cannot establish that another project has no callers
        for (var current = directory; !SourceFiles.IsCheckoutRoot(current) && current.Parent is { } parent; current = parent)
        {
            if (parent.EnumerateFiles("*.sln*").Any() || parent.EnumerateFiles("*.csproj").Any())
            {
                return "Choose a standalone project. Callers in an enclosing solution cannot be checked.";
            }
        }

        var projects = SourceFiles.Enumerate(directory, path => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase));
        var files = projects.Take(2).ToList();
        if (files is not [var file] || file.DirectoryName != root || !file.Extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return "Run --update-callers from a single C# project folder without nested projects.";
        }

        using var stream = file.OpenRead();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(stream, settings);
        var project = XDocument.Load(reader);
        if (project.Descendants().Any(item => item.Name.LocalName is "Compile" or "ProjectReference" or "Using"
            or "EnableDefaultCompileItems" or "EnableDefaultItems" or "DefaultItemExcludes" or "Import"))
        {
            return "Choose an isolated C# project with default source files and no project references or custom imports.";
        }

        return string.Empty;
    }

    private static bool MatchesPlan(SyntaxTree tree, PlannedSourceEdit plan)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var original = FileContent.Decode(plan.OriginalBytes, plan.Encoding);
        return tree.FilePath.Equals(plan.SourcePath, comparison) && tree.GetText().ToString() == original;
    }

    private static bool IsOrdinary(ClassDeclarationSyntax type)
    {
        return type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax
            && type.TypeParameterList == null && type.BaseList == null && type.ParameterList == null
            && !type.Modifiers.Any(SyntaxKind.PartialKeyword) && !type.Modifiers.Any(SyntaxKind.FileKeyword);
    }

    private static List<FileEditPlan> Failure(string error)
    {
        return [new PlannedSourceEdit { Error = error }];
    }
}
