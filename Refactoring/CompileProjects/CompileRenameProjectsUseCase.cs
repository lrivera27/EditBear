using System.Xml.Linq;
using EditBear.Editing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class CompileRenameProjectsUseCase : IUseCase<CompileRenameProjectsRequest, List<RefactoringProject>>
{
    private const int MaxSymbols = 4;

    public Result<List<RefactoringProject>> Execute(CompileRenameProjectsRequest request)
    {
        if (request.Projects.Count == 0)
            return new Result<List<RefactoringProject>>.Failure("Expected at least one C# project.");

        // Limit compilation to the selected source files and their conditional symbols
        var trees = request.Projects
            .SelectMany(project => project.Trees)
            .ToList();
        var symbols = request.Projects
            .SelectMany(ConditionalSymbols)
            .ToList();

        if (symbols.Count > MaxSymbols)
            return new Result<List<RefactoringProject>>.Failure("Cannot verify conditional compilation with more than four project-specific symbols.");

        // Retain the original byte snapshots for the selected scope
        var paths = trees
            .Select(tree => tree.FilePath)
            .ToHashSet(SourcePaths.Comparer);
        var files = request.Source.Files
            .Where(file => paths.Contains(file.Path))
            .ToList();

        try
        {
            // Compile each configuration with independent symbols and shared assembly metadata
            var platform = new FrameworkReferences(request.Source.Compilation.References);
            var configurations = new List<RefactoringProject>();

            for (var mask = 0; mask < 1 << symbols.Count; mask++)
            {
                var active = symbols
                    .Where((symbol, index) => (mask & 1 << index) != 0)
                    .ToLookup(symbol => symbol.Project, symbol => symbol.Name, SourcePaths.Comparer);
                var builds = CompileProjects(request, platform, active);

                if (builds is not Result<List<CSharpCompilation>>.Success { Value: var projects })
                    return builds.PropagateFailure<List<RefactoringProject>>();

                var snapshot = new RefactoringProject
                {
                    Root = request.Source.Root,
                    VisualBasic = request.Source.VisualBasic,
                    Files = files,
                    Compilations = projects
                };
                configurations.Add(snapshot);
            }

            // An unreachable branch may still contain a reference that cannot be bound
            var unreachable = configurations
                .SelectMany(project => project.Trees)
                .SelectMany(Branches)
                .GroupBy(branch => new { branch.SyntaxTree.FilePath, branch.SpanStart })
                .Any(group => !group.Any(branch => branch.BranchTaken));

            if (unreachable)
                return new Result<List<RefactoringProject>>.Failure("Cannot verify an unreachable conditional branch during rename.");

            return new Result<List<RefactoringProject>>.Success(configurations);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<List<RefactoringProject>>.Failure(exception.Message);
        }
    }

    private IEnumerable<ProjectSymbol> ConditionalSymbols(RenameProject project)
    {
        // The same symbol can have independent values in a library and its caller
        return project.Trees
            .SelectMany(Branches)
            .OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(directive => directive.Condition
                .DescendantNodesAndSelf()
                .OfType<IdentifierNameSyntax>())
            .Select(name => name.Identifier.ValueText)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .Select(name => new ProjectSymbol { Project = project.Path, Name = name });
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> Branches(SyntaxTree tree)
    {
        var root = tree.GetRoot();

        if (!root.ContainsDirectives)
            return [];

        return root
            .DescendantTrivia(node => node.ContainsDirectives)
            .Where(trivia => trivia.IsDirective)
            .Select(trivia => trivia.GetStructure())
            .OfType<BranchingDirectiveTriviaSyntax>();
    }

    private Result<List<CSharpCompilation>> CompileProjects(
        CompileRenameProjectsRequest request,
        FrameworkReferences platform,
        ILookup<string, string> active)
    {
        var compiled = new Dictionary<string, CSharpCompilation>(SourcePaths.Comparer);
        var projects = new List<CSharpCompilation>();
        var framework = request.Projects[0].Settings
            .Descendants("TargetFramework")
            .FirstOrDefault()?.Value;

        foreach (var project in request.Projects)
        {
            var settings = project.Settings;
            var conditional = settings
                .Descendants()
                .Attributes()
                .Any(attribute => attribute.Name.LocalName.Equals("Condition", StringComparison.OrdinalIgnoreCase));

            if (conditional)
                return new Result<List<CSharpCompilation>>.Failure($"Cannot verify conditional settings in {project.Path}.");

            var targets = settings
                .Descendants("TargetFramework")
                .ToList();

            if (targets is not [var target] || target.Value is not ("net8.0" or "net10.0") || target.Value != framework)
                return new Result<List<CSharpCompilation>>.Failure($"Use one matching net8.0 or net10.0 target for {project.Path}.");

            var imports = Imports(settings);

            if (imports == null)
                return new Result<List<CSharpCompilation>>.Failure($"Cannot verify project imports in {project.Path}.");

            var inputs = request.Libraries[project.Path];
            var compiler = project.Trees.Any(platform.UsesCompiler);
            var references = platform.Load(inputs.Libraries, includeCompiler: compiler, framework: framework);
            var supplied = Dependencies(project, compiled);
            references.AddRange(supplied);
            var options = new CSharpParseOptions(preprocessorSymbols: active[project.Path]);
            var compilation = Compile(project, references, imports, options);
            compiled.Add(project.Path, compilation);
            projects.Add(compilation);
        }

        return new Result<List<CSharpCompilation>>.Success(projects);
    }

    private List<string>? Imports(XDocument settings)
    {
        var imports = ProjectFiles.NamespaceImports(settings);

        if (imports == null)
            return null;

        var optional = settings
            .Descendants("ImplicitUsings")
            .ToList();

        if (optional.Count == 0)
            return imports;

        if (optional is not [var element])
            return null;

        var xml = element.ToString();
        var implicitUsings = ProjectFiles.ImplicitUsings(xml);

        if (implicitUsings != null)
            imports.Add(implicitUsings.Text);

        return imports;
    }

    private IEnumerable<CompilationReference> Dependencies(
        RenameProject project,
        Dictionary<string, CSharpCompilation> compiled)
    {
        var direct = project.References.Select(path => compiled[path]);
        var inherited = direct
            .SelectMany(library => library.References)
            .OfType<CompilationReference>()
            .Select(reference => reference.Compilation);

        return direct
            .Concat(inherited)
            .Distinct()
            .Select(library => library.ToMetadataReference());
    }

    private CSharpCompilation Compile(
        RenameProject project,
        List<MetadataReference> references,
        List<string> imports,
        CSharpParseOptions parseOptions)
    {
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var trees = project.Trees
            .Select(tree => Configure(tree, parseOptions))
            .ToList();

        if (imports.Count > 0)
        {
            var text = string.Join(Environment.NewLine, imports);
            var generated = CSharpSyntaxTree.ParseText(text, parseOptions);
            trees.Add(generated);
        }

        var name = project.Settings
            .Descendants("AssemblyName")
            .FirstOrDefault()?.Value ?? Path.GetFileNameWithoutExtension(project.Path);

        return CSharpCompilation.Create(name, trees, references, options);
    }

    private SyntaxTree Configure(SyntaxTree tree, CSharpParseOptions options)
    {
        if (tree.Options.Equals(options))
            return tree;

        var root = tree.GetRoot();

        if (!root.ContainsDirectives)
            return tree.WithRootAndOptions(root, options);

        var text = tree.GetText();

        return CSharpSyntaxTree.ParseText(text, options, tree.FilePath);
    }
}
