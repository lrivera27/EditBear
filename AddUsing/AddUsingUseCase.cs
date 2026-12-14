using System.Xml;
using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.AddUsing;

internal class AddUsingUseCase(ApplyFileEditsUseCase apply)
{
    public AddUsingResult Execute(string file, string name, List<string> references, bool preview)
    {
        try
        {
            var request = new EditSourceRequest { SourcePath = file };
            var roots = new EditProjectRoots();
            var root = roots.Resolve(request, requireCheck: true);
            if (root == null)
            {
                return AddUsingResult.Failure($"Choose an existing C# file. Review '{file}'.");
            }

            var scopeError = CheckScope(root);
            if (scopeError.Length > 0)
            {
                return AddUsingResult.Failure(scopeError);
            }

            var load = RefactorProject.Load(root, references, SourceScope.Project);
            if (load.Project is not { } project)
            {
                return AddUsingResult.Failure(load.Error);
            }

            if (project.Incomplete.Length > 0)
            {
                return AddUsingResult.Failure(project.Incomplete);
            }

            var path = Path.GetFullPath(file);
            var tree = project.Find(path);
            if (tree == null || project.VisualBasicFiles.Count > 0)
            {
                return AddUsingResult.Failure("Choose a file in one C# source scope without VB sources.");
            }

            return Add(project, tree, name, preview);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException)
        {
            return AddUsingResult.Failure($"Cannot check the import. {error.Message}");
        }
    }

    public AddUsingResult Execute(string diagnostic, bool preview)
    {
        try
        {
            // Never open a path supplied by the log. Match it against the current project's own error
            var root = Environment.CurrentDirectory;
            var projects = new DirectoryInfo(root).EnumerateFiles("*.csproj").Take(2).ToList();
            if (projects is not [var file] || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return AddUsingResult.Failure("Run --from-build in one local C# project directory.");
            }

            var scopeError = CheckScope(root);
            if (scopeError.Length > 0)
            {
                return AddUsingResult.Failure(scopeError);
            }

            var load = RefactorProject.Load(root, [], SourceScope.Project);
            if (load.Project is not { } project)
            {
                return AddUsingResult.Failure(load.Error);
            }

            var errors = project.Snapshot.Compilation.GetDiagnostics()
                .Where(item => item.Severity == DiagnosticSeverity.Error).Take(2).ToList();
            if (project.Incomplete.Length > 0 || project.VisualBasicFiles.Count > 0
                || errors is not [{ Id: "CS0246" } error] || error.Location.SourceTree is not { } tree
                || tree.GetRoot().FindToken(error.Location.SourceSpan.Start).Parent is not SimpleNameSyntax use
                || !Matches(diagnostic, file, error, use))
            {
                return AddUsingResult.Failure("Expected one current CS0246 at the same file, position and type. Rebuild and retry.");
            }

            return Add(project, tree, use.Identifier.ValueText, preview, error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException)
        {
            return AddUsingResult.Failure($"Cannot check the import. {error.Message}");
        }
    }

    private static bool Matches(string diagnostic, FileInfo project, Diagnostic error, SimpleNameSyntax use)
    {
        var location = use.Identifier.GetLocation().GetLineSpan();
        var start = location.StartLinePosition;
        var message = error.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        var suffix = $" [{project.FullName}]";
        var text = diagnostic.EndsWith(suffix, StringComparison.Ordinal) ? diagnostic[..^suffix.Length] : diagnostic;
        var detail = $"({start.Line + 1},{start.Character + 1}): error CS0246: {message}";
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, location.Path);
        return text == location.Path + detail || text == relative + detail;
    }

    private static string CheckScope(string root)
    {
        var projects = Directory.EnumerateFiles(root, "*.csproj").Take(2).ToList();
        if (projects.Count == 0)
        {
            return string.Empty;
        }

        if (projects.Count > 1)
        {
            return "Choose one C# project without overlapping project files.";
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = File.OpenRead(projects[0]);
        using var reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.GetAttribute("Sdk") is { } sdk && sdk != "Microsoft.NET.Sdk")
            {
                return "Choose a default Microsoft.NET.Sdk project without additional SDK imports.";
            }

            var element = reader.LocalName.ToLowerInvariant();
            if (element is "compile" or "projectreference" or "reference" or "packagereference"
                or "frameworkreference" or "analyzer" or "using" or "import" or "sdk" or "targetframeworks"
                or "enabledefaultcompileitems" or "enabledefaultitems" or "defaultitemexcludes")
            {
                return $"Cannot verify '{reader.LocalName}'. Choose default C# sources without custom imports or references.";
            }
        }

        return string.Empty;
    }

    private AddUsingResult Add(
        RefactorProject project,
        SyntaxTree tree,
        string name,
        bool preview,
        Diagnostic? selected = null)
    {
        var original = project.Snapshot;
        var compilation = original.Compilation;
        var root = tree.GetCompilationUnitRoot();
        var targets = new List<SimpleNameSyntax>();
        IEnumerable<Diagnostic> errors = selected == null
            ? compilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error)
            : [selected];
        foreach (var error in errors)
        {
            if (error.Id != "CS0246" || error.Location.SourceTree != tree
                || root.FindToken(error.Location.SourceSpan.Start).Parent is not SimpleNameSyntax use
                || use.Identifier.ValueText != name || use.Parent is QualifiedNameSyntax or AliasQualifiedNameSyntax
                || use.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null || use.Parent is AttributeSyntax)
            {
                return AddUsingResult.Failure($"Choose an unresolved bare type and fix other errors first. {error}");
            }

            targets.Add(use);
        }

        if (targets.Count == 0)
        {
            return AddUsingResult.Failure($"No unresolved bare type '{name}' in this file.");
        }

        var arity = targets[0].Arity;
        if (targets.Any(use => use.Arity != arity))
        {
            return AddUsingResult.Failure($"Incompatible uses of '{name}'. Qualify the intended types.");
        }

        var candidates = Candidates(compilation, name, arity);
        if (candidates.Count == 0)
        {
            return AddUsingResult.Failure($"No accessible namespace type '{name}' in this scope. Check sources or --reference Library.dll.");
        }

        if (candidates is not [var candidate])
        {
            var choices = candidates.Select(type => type.ToDisplayString()).Order(StringComparer.Ordinal).Take(3);
            return AddUsingResult.Failure($"Ambiguous '{name}'. Qualify the intended type from {string.Join(", ", choices)}.");
        }

        var space = candidate.ContainingNamespace.ToDisplayString();
        var changes = Insert(root, space);
        var errorMessage = project.Change(changes);
        if (errorMessage.Length > 0)
        {
            return AddUsingResult.Failure(errorMessage);
        }

        var validation = project.Validate();
        if (validation.Length > 0)
        {
            return AddUsingResult.Failure(validation);
        }

        var before = original.GetSemanticModel(tree);
        var bindings = ImportBindings.Verify(before, project, changes, targets, candidate);
        if (bindings.Length > 0)
        {
            return AddUsingResult.Failure(bindings);
        }

        var plans = project.Plans();
        var files = apply.Execute(plans, preview);
        return new AddUsingResult { Namespace = space, Files = files };
    }

    private static List<INamedTypeSymbol> Candidates(CSharpCompilation compilation, string name, int arity)
    {
        var candidates = new List<INamedTypeSymbol>();
        var pending = new Stack<INamespaceSymbol>();
        pending.Push(compilation.GlobalNamespace);
        while (pending.TryPop(out var space))
        {
            foreach (var child in space.GetNamespaceMembers())
            {
                pending.Push(child);
            }

            if (space.IsGlobalNamespace)
            {
                continue;
            }

            foreach (var type in space.GetTypeMembers(name, arity))
            {
                var assembly = type.ContainingAssembly.Name;
                // The runtime assembly list also includes EditBear and its compiler libraries
                if (type.IsFileLocal || assembly == typeof(AddUsingUseCase).Assembly.GetName().Name
                    || assembly is "Microsoft.CodeAnalysis" or "Microsoft.CodeAnalysis.CSharp" or "Microsoft.CodeAnalysis.VisualBasic")
                {
                    continue;
                }

                if (compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
                {
                    candidates.Add(type);
                }
            }
        }

        return candidates;
    }

    private static SourceChanges Insert(CompilationUnitSyntax root, string space)
    {
        var tree = root.SyntaxTree;
        var text = tree.GetText();
        var source = text.ToString();
        var newline = FileContent.GetLineBreak(source);
        var position = root.Usings.LastOrDefault()?.FullSpan.End ?? root.Externs.LastOrDefault()?.FullSpan.End;
        if (position == null)
        {
            // Keep the file header and directives first, and documentation attached to the declaration
            var token = root.GetFirstToken();
            var docs = token.LeadingTrivia.FirstOrDefault(item => item.GetStructure() is DocumentationCommentTriviaSyntax);
            var start = docs.RawKind == 0 ? token.SpanStart : docs.FullSpan.Start;
            position = text.Lines.GetLineFromPosition(start).Start;
        }

        var changes = new SourceChanges();
        changes.Insert(tree, position.Value, $"using {space};{newline}");
        return changes;
    }
}
