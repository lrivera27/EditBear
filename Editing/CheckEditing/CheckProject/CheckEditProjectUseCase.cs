using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Editing;

public class CheckEditProjectUseCase(EditCompilation metadata) : IUseCase<CheckEditProjectRequest, Unit>
{
    private const int MaxSymbols = 4;
    private const string Invalid = "Could not verify restored inputs. Use --reference Library.dll or see edit --help project-references.";
    private readonly Dictionary<string, CompiledLibrary> verifiedLibraries = new(SourcePaths.Comparer);

    public Result<Unit> Execute(CheckEditProjectRequest request)
    {
        try
        {
            // Resolve the project's imports and compiler references
            var project = PrepareSources(request.Project.Sources, request.Libraries);

            // Read each dependency once, including proposed edits from every group
            var loaded = ReadDependencies(request.Libraries, request.Project.Changes);

            if (loaded is not Result<Dictionary<string, ProjectSources>>.Success { Value: var dependencies })
                return loaded.PropagateFailure<Unit>();

            // Check the entire graph under each reachable combination of symbols
            var error = Verify(project, dependencies, request.Project.Strict);

            return Result<Unit>.FromValidation(Unit.Value, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<Unit>.Failure(exception.Message);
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

    private string? Verify(ProjectSources project, Dictionary<string, ProjectSources> dependencies, bool strict)
    {
        var files = dependencies.Values
            .SelectMany(library => library.Files)
            .Concat(project.Files);
        var conditional = files
            .Where(f => f.Text.Contains('#'))
            .Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path))
            .ToList();
        var directives = conditional
            .SelectMany(Branches)
            .ToList();
        var symbols = directives
            .OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(d => d.Condition
                    .DescendantNodesAndSelf()
                    .OfType<IdentifierNameSyntax>())
            .Select(i => i.Identifier.ValueText)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        if (symbols.Count > MaxSymbols)
            return "Cannot verify conditional compilation with more than four symbols.";

        var changed = files
            .Where(f => f.Text != f.Original)
            .Select(f => f.Path)
            .ToHashSet();
        var pending = directives
            .Where(d => changed.Contains(d.SyntaxTree.FilePath))
            .Select(Key)
            .ToHashSet();

        for (var mask = 0; mask < 1 << symbols.Count; mask++)
        {
            var active = symbols
                .Where((s, i) => (mask & 1 << i) != 0)
                .ToList();
            var options = new CSharpParseOptions(preprocessorSymbols: active);
            var checkedLibraries = CompileDependencies(project, dependencies, options);

            if (checkedLibraries is not Result<ProjectMetadata>.Success { Value: var references })
            {
                var failure = checkedLibraries.PropagateFailure<Unit>();

                return ConfigurationError(symbols, active, failure.Error);
            }

            var trees = project.Files
                .Select(f => CSharpSyntaxTree.ParseText(f.Text, options, f.Path))
                .ToList();

            if (pending.Count > 0)
            {
                var taken = TakenBranches(trees, references.Current);
                pending.ExceptWith(taken);
            }

            var issue = Compare(project.Files, trees, references, strict);

            if (issue != null)
                return ConfigurationError(symbols, active, issue);
        }

        return pending.Count == 0 ? null : "Cannot verify conditional compilation. An edited branch is unreachable.";
    }

    private string ConfigurationError(List<string> symbols, List<string> active, string issue)
    {
        if (symbols.Count == 0)
            return issue;

        return $"Failed compiler check during conditional compilation with {string.Join(", ", active)} defined. {issue}";
    }

    private IEnumerable<string> TakenBranches(List<SyntaxTree> trees, List<MetadataReference> references)
    {
        return references
            .OfType<CompilationReference>()
            .SelectMany(reference => reference.Compilation.SyntaxTrees)
            .Concat(trees)
            .SelectMany(Branches)
            .Where(branch => branch.BranchTaken)
            .Select(Key);
    }

    private Result<ProjectMetadata> CompileDependencies(
        ProjectSources project,
        Dictionary<string, ProjectSources> dependencies,
        CSharpParseOptions options)
    {
        foreach (var path in project.Dependencies)
        {
            var sources = dependencies[path];
            var references = References(sources);
            var library = CompileLibrary(path, sources.Files, references, options);

            if (library is not Result<CompiledLibrary>.Success { Value: var verified })
                return library.PropagateFailure<ProjectMetadata>();

            verifiedLibraries[path] = verified;
        }

        var resolved = References(project);

        return new Result<ProjectMetadata>.Success(resolved);
    }

    private ProjectMetadata References(ProjectSources sources)
    {
        var references = new ProjectMetadata { Current = [.. sources.Assemblies], Original = [.. sources.Assemblies] };

        foreach (var project in sources.Dependencies)
        {
            var library = verifiedLibraries[project];
            references.Current.Add(library.Current);
            references.Original.Add(library.Original);
        }

        return references;
    }

    private Result<CompiledLibrary> CompileLibrary(
        string path,
        List<SourceChange> files,
        ProjectMetadata dependencies,
        CSharpParseOptions parseOptions)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        if (verifiedLibraries.TryGetValue(path, out var previousBuild) && Unchanged(previousBuild, files, dependencies, parseOptions))
            return new Result<CompiledLibrary>.Success(previousBuild);

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var trees = files.Select(file => CSharpSyntaxTree.ParseText(file.Text, parseOptions, file.Path));
        var current = CSharpCompilation.Create(name, trees, dependencies.Current, options);
        var diagnostics = new CompilerErrors();
        var error = diagnostics
            .Ordered(current)
            .FirstOrDefault();

        if (error != null)
            return new Result<CompiledLibrary>.Failure($"compiler error {error}");

        var original = OriginalCompilation(current, files, dependencies);
        var proposed = current.ToMetadataReference();
        var previous = original == current ? proposed : original.ToMetadataReference();
        var result = new CompiledLibrary { Current = proposed, Original = previous };

        return new Result<CompiledLibrary>.Success(result);
    }

    private bool Unchanged(
        CompiledLibrary library,
        List<SourceChange> files,
        ProjectMetadata dependencies,
        CSharpParseOptions options)
    {
        var current = library.Current.Compilation;
        var original = library.Original.Compilation;

        if (!current.References.SequenceEqual(dependencies.Current))
            return false;

        if (!original.References.SequenceEqual(dependencies.Original))
            return false;

        if (current.SyntaxTrees.Any(tree => !tree.Options.Equals(options)))
            return false;

        var paths = files.Select(file => file.Path);
        var previousPaths = current.SyntaxTrees.Select(tree => tree.FilePath);

        if (!previousPaths.SequenceEqual(paths))
            return false;

        var proposed = files.Select(file => file.Text);
        var baseline = files.Select(file => file.Original ?? file.Text);
        var currentText = current.SyntaxTrees.Select(SourceText);
        var originalText = original.SyntaxTrees.Select(SourceText);

        return currentText.SequenceEqual(proposed) && originalText.SequenceEqual(baseline);
    }

    private string SourceText(SyntaxTree tree)
    {
        return tree
            .GetText()
            .ToString();
    }

    private CSharpCompilation OriginalCompilation(
        CSharpCompilation compilation,
        List<SourceChange> files,
        ProjectMetadata dependencies)
    {
        var previous = dependencies.Current.SequenceEqual(dependencies.Original)
            ? compilation
            : compilation.WithReferences(dependencies.Original);
        var trees = compilation.SyntaxTrees;

        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];

            if (file.Original == null || file.Original == file.Text)
                continue;

            var tree = trees[index];
            var original = CSharpSyntaxTree.ParseText(file.Original, (CSharpParseOptions)tree.Options, tree.FilePath);
            previous = previous.ReplaceSyntaxTree(tree, original);
        }

        return previous;
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> Branches(SyntaxTree tree)
    {
        return tree
            .GetRoot()
            .DescendantTrivia()
            .Where(t => t.IsDirective)
            .Select(t => t.GetStructure())
            .OfType<BranchingDirectiveTriviaSyntax>();
    }

    private string Key(SyntaxNode node) => $"{node.SyntaxTree.FilePath}:{node.SpanStart}";

    private string? Compare(
        List<SourceChange> files,
        List<SyntaxTree> trees,
        ProjectMetadata metadata,
        bool strict)
    {
        var syntax = trees
            .SelectMany(t => t.GetDiagnostics())
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

        if (syntax != null)
            return $"Invalid C# edit. syntax error {syntax}";

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);
        var compilation = CSharpCompilation.Create("EditCheck", trees, metadata.Current, options);
        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(compilation);

        if (errors.Count == 0)
            return null;

        if (strict)
            return $"compiler error {errors[0]}";

        var previous = OriginalCompilation(compilation, files, metadata);

        return diagnostics.Compare(previous, errors);
    }
}
