using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Editing;

public class CheckEditProjectUseCase : IUseCase<EditProjectGraph, Unit>
{
    private const int MaxSymbols = 4;
    // For small projects the cost of starting parallel workers can exceed the parsing and binding work
    private const int ParallelSourceCharacters = 40_000;
    private readonly Dictionary<string, CompilationReference> previousSiblings = new(StringComparer.Ordinal);

    public Result<Unit> Execute(EditProjectGraph graph)
    {
        // Parse proposed sources once in project order
        var defaults = ParseGraph(graph);

        // Identify the symbols that can change binding anywhere in the graph
        var directives = FindBranches(defaults).ToList();
        var symbols = ConditionalSymbols(directives);

        if (symbols.Count > MaxSymbols)
            return new Result<Unit>.Failure("Cannot verify conditional compilation with more than four symbols.");

        try
        {
            // Validate every configuration and require each edited branch to be reachable
            var issue = Verify(graph, defaults, directives, symbols);

            return Result<Unit>.FromValidation(Unit.Value, issue);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<Unit>.Failure(exception.Message);
        }
    }

    private ProjectTrees ParseGraph(EditProjectGraph graph)
    {
        var root = ParseDefaults(graph.Root.Files);
        var libraries = new Dictionary<string, SyntaxTree[]>(SourcePaths.Comparer);

        foreach (var path in graph.Root.Dependencies)
        {
            var sources = graph.Libraries[path];
            var previous = previousSiblings.GetValueOrDefault(path);
            var trees = ParseDefaults(sources.Files, previous);
            libraries.Add(path, trees);
        }

        return new ProjectTrees { Root = root, Libraries = libraries };
    }

    private SyntaxTree[] ParseDefaults(
        List<SourceChange> files,
        CompilationReference? previous = null)
    {
        if (previous?.Compilation is CSharpCompilation cached && SameSources(cached, files))
            return cached.SyntaxTrees.ToArray();

        var parallel = UseParallelBuild(files);

        return ParseInOrder(files, parallel, file => CSharpSyntaxTree.ParseText(file.Text, path: file.Path));
    }

    private bool SameSources(CSharpCompilation cached, List<SourceChange> files)
    {
        var trees = cached.SyntaxTrees;

        if (trees.Length != files.Count)
            return false;

        for (var index = 0; index < files.Count; index++)
        {
            var tree = trees[index];
            var file = files[index];

            if (tree.FilePath != file.Path)
                return false;

            if (!tree.Options.Equals(CSharpParseOptions.Default))
                return false;

            var text = tree
                .GetText()
                .ToString();

            if (text != file.Text)
                return false;
        }

        return true;
    }

    private bool UseParallelBuild(List<SourceChange> files)
    {
        if (Environment.ProcessorCount == 1)
            return false;

        var characters = files.Sum(file => (long)file.Text.Length);

        return characters >= ParallelSourceCharacters;
    }

    private SyntaxTree[] ParseInOrder<T>(
        IReadOnlyList<T> sources,
        bool parallel,
        Func<T, SyntaxTree> parse)
    {
        if (sources is [var only])
            return [parse(only)];

        if (!parallel)
        {
            return sources
                .Select(parse)
                .ToArray();
        }

        // Keep source order even when a later file finishes parsing first
        var trees = new SyntaxTree[sources.Count];
        Parallel.For(0, sources.Count, index =>
        {
            trees[index] = parse(sources[index]);
        });

        return trees;
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> FindBranches(ProjectTrees trees)
    {
        var libraries = trees.Libraries.Values.SelectMany(library => library);

        return trees.Root
            .Concat(libraries)
            .SelectMany(Branches);
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> Branches(SyntaxTree tree)
    {
        var root = tree.GetRoot();

        if (!root.ContainsDirectives)
            return [];

        return root
            .DescendantTrivia(node => node.ContainsDirectives)
            .Where(t => t.IsDirective)
            .Select(t => t.GetStructure())
            .OfType<BranchingDirectiveTriviaSyntax>();
    }

    private List<string> ConditionalSymbols(List<BranchingDirectiveTriviaSyntax> directives)
    {
        return directives
            .OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(d => d.Condition
                .DescendantNodesAndSelf()
                .OfType<IdentifierNameSyntax>())
            .Select(i => i.Identifier.ValueText)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private string? Verify(
        EditProjectGraph graph,
        ProjectTrees defaults,
        List<BranchingDirectiveTriviaSyntax> directives,
        List<string> symbols)
    {
        var pending = ChangedBranches(graph, directives);
        var conditional = directives
            .Select(directive => directive.SyntaxTree)
            .ToHashSet();
        var multipleChecks = symbols.Count > 0;
        var template = ProjectTemplate(graph.Root, multipleChecks);

        // Check dependencies first and keep the earliest failure in symbol order
        foreach (var options in Configurations(symbols))
        {
            var trees = Configure(defaults, options, conditional);
            var resolved = CompileDependencies(graph, trees);

            if (resolved is not Result<Dictionary<string, CompilationReference>>.Success { Value: var libraries })
            {
                var failure = resolved.PropagateFailure<Unit>();

                return ConfigurationError(multipleChecks, options, failure.Error);
            }

            if (pending.Count > 0)
            {
                var branches = trees == defaults ? directives : FindBranches(trees);
                var taken = branches
                    .Where(branch => branch.BranchTaken)
                    .Select(BranchKey);
                pending.ExceptWith(taken);
            }

            var issue = CheckProject(graph, template, trees.Root, libraries);

            if (issue != null)
                return ConfigurationError(multipleChecks, options, issue);
        }

        return pending.Count == 0 ? null : "Cannot verify conditional compilation. An edited branch is unreachable.";
    }

    private HashSet<string> ChangedBranches(EditProjectGraph graph, List<BranchingDirectiveTriviaSyntax> directives)
    {
        if (directives.Count == 0)
            return [];

        var changed = graph.Libraries.Values
            .SelectMany(library => library.Files)
            .Concat(graph.Root.Files)
            .Where(file => file.Text != file.Original)
            .Select(file => file.Path)
            .ToHashSet();

        return directives
            .Where(directive => changed.Contains(directive.SyntaxTree.FilePath))
            .Select(BranchKey)
            .ToHashSet();
    }

    private string BranchKey(SyntaxNode node) => $"{node.SyntaxTree.FilePath}:{node.SpanStart}";

    private CSharpCompilation ProjectTemplate(ProjectSources project, bool multipleChecks)
    {
        // Each configuration starts with the same external references and its own syntax trees
        var parallel = multipleChecks || UseParallelBuild(project.Files);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, concurrentBuild: parallel);

        return CSharpCompilation.Create("EditCheck", references: project.Assemblies, options: options);
    }

    private IEnumerable<CSharpParseOptions> Configurations(List<string> symbols)
    {
        yield return CSharpParseOptions.Default;

        for (var mask = 1; mask < 1 << symbols.Count; mask++)
        {
            var active = symbols
                .Where((symbol, index) => (mask & 1 << index) != 0)
                .ToList();

            yield return new CSharpParseOptions(preprocessorSymbols: active);
        }
    }

    private ProjectTrees Configure(
        ProjectTrees defaults,
        CSharpParseOptions options,
        HashSet<SyntaxTree> conditional)
    {
        if (options == CSharpParseOptions.Default)
            return defaults;

        var root = ApplySymbols(defaults.Root, options, conditional);
        var libraries = defaults.Libraries.ToDictionary(
            pair => pair.Key,
            pair => ApplySymbols(pair.Value, options, conditional),
            SourcePaths.Comparer);

        return new ProjectTrees { Root = root, Libraries = libraries };
    }

    private SyntaxTree[] ApplySymbols(
        SyntaxTree[] defaults,
        CSharpParseOptions options,
        HashSet<SyntaxTree> conditional)
    {
        var characters = defaults.Sum(tree => (long)tree.Length);
        var parallel = characters >= ParallelSourceCharacters;

        return ParseInOrder(defaults, parallel, tree =>
        {
            // ConditionalAttribute can change binding even when the syntax stays the same
            if (!conditional.Contains(tree))
            {
                var root = tree.GetRoot();

                return tree.WithRootAndOptions(root, options);
            }

            var text = tree.GetText();

            return CSharpSyntaxTree.ParseText(text, options, tree.FilePath);
        });
    }

    private Result<Dictionary<string, CompilationReference>> CompileDependencies(
        EditProjectGraph graph,
        ProjectTrees trees)
    {
        var libraries = new Dictionary<string, CompilationReference>(SourcePaths.Comparer);

        foreach (var path in graph.Root.Dependencies)
        {
            var sources = graph.Libraries[path];
            var references = References(sources, libraries);
            var result = CheckSibling(path, trees.Libraries[path], references);

            if (result is not Result<CompilationReference>.Success { Value: var verified })
                return result.PropagateFailure<Dictionary<string, CompilationReference>>();

            libraries.Add(path, verified);
        }

        // Only the previous caller's successful compilations may be reused, with exact project paths
        previousSiblings.Clear();

        foreach (var library in libraries)
        {
            previousSiblings.Add(library.Key, library.Value);
        }

        return new Result<Dictionary<string, CompilationReference>>.Success(libraries);
    }

    private List<MetadataReference> References(ProjectSources project, Dictionary<string, CompilationReference> libraries)
    {
        if (project.Dependencies.Count == 0)
            return project.Assemblies;

        var references = new List<MetadataReference>(project.Assemblies);

        foreach (var dependency in project.Dependencies)
        {
            references.Add(libraries[dependency]);
        }

        return references;
    }

    private Result<CompilationReference> CheckSibling(
        string project,
        SyntaxTree[] trees,
        List<MetadataReference> libraries)
    {
        var cached = previousSiblings.GetValueOrDefault(project);

        if (cached != null && MatchesInputs(cached.Compilation, trees, libraries))
            return new Result<CompilationReference>.Success(cached);

        var name = Path.GetFileNameWithoutExtension(project);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var compilation = CSharpCompilation.Create(name, trees, libraries, options);
        var diagnostics = new CompilerErrors();
        var error = diagnostics
            .Ordered(compilation)
            .FirstOrDefault();

        if (error != null)
            return new Result<CompilationReference>.Failure($"compiler error {error}");

        var reference = compilation.ToMetadataReference();

        return new Result<CompilationReference>.Success(reference);
    }

    private bool MatchesInputs(Compilation previous, SyntaxTree[] trees, List<MetadataReference> references)
    {
        if (!previous.References.SequenceEqual(references))
            return false;

        // ParseDefaults reuses a tree only for identical paths, contents and options
        return previous.SyntaxTrees.SequenceEqual(trees);
    }

    private string? CheckProject(
        EditProjectGraph graph,
        CSharpCompilation template,
        SyntaxTree[] trees,
        Dictionary<string, CompilationReference> libraries)
    {
        var syntax = trees
            .SelectMany(tree => tree.GetDiagnostics())
            .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        if (syntax != null)
            return $"Invalid C# edit. syntax error {syntax}";

        var project = template.AddSyntaxTrees(trees);

        if (libraries.Count != 0)
        {
            var dependencies = graph.Root.Dependencies.Select(path => libraries[path]);
            project = project.AddReferences(dependencies);
        }

        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(project);

        if (errors.Count == 0)
            return null;

        if (graph.Strict)
            return $"compiler error {errors[0]}";

        // Only an ordinary edit with compiler errors needs the original graph
        var previous = OriginalProject(graph, project, libraries);

        return diagnostics.Compare(previous, errors);
    }

    private CSharpCompilation OriginalProject(
        EditProjectGraph graph,
        CSharpCompilation project,
        Dictionary<string, CompilationReference> libraries)
    {
        if (libraries.Count == 0)
            return OriginalCompilation(project, graph.Root.Files);

        var originals = new Dictionary<string, CompilationReference>(SourcePaths.Comparer);

        foreach (var path in graph.Root.Dependencies)
        {
            var reference = libraries[path];
            var current = (CSharpCompilation)reference.Compilation;
            var sources = graph.Libraries[path];
            var original = RestoreInputs(current, sources, originals);
            originals.Add(path, original == current ? reference : original.ToMetadataReference());
        }

        return RestoreInputs(project, graph.Root, originals);
    }

    private CSharpCompilation RestoreInputs(
        CSharpCompilation current,
        ProjectSources project,
        Dictionary<string, CompilationReference> originals)
    {
        var references = References(project, originals);
        var baseline = current.References.SequenceEqual(references) ? current : current.WithReferences(references);

        return OriginalCompilation(baseline, project.Files);
    }

    private CSharpCompilation OriginalCompilation(CSharpCompilation compilation, List<SourceChange> files)
    {
        var trees = compilation.SyntaxTrees;
        SyntaxTree[]? originals = null;

        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];

            if (file.Text == file.Original || file.Original == null)
                continue;

            originals ??= trees.ToArray();
            var options = (CSharpParseOptions)trees[i].Options;
            originals[i] = CSharpSyntaxTree.ParseText(file.Original, options, file.Path);
        }

        if (originals == null)
            return compilation;

        // Rebuild the baseline once, even for a batch that changed every file
        var empty = compilation.RemoveAllSyntaxTrees();

        return empty.AddSyntaxTrees(originals);
    }

    private string ConfigurationError(bool multipleChecks, CSharpParseOptions options, string issue)
    {
        if (!multipleChecks)
            return issue;

        var active = string.Join(", ", options.PreprocessorSymbolNames);

        return $"Failed compiler check during conditional compilation with {active} defined. {issue}";
    }
}
