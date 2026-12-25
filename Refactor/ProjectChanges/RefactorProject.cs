using System.Xml;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactor;

internal class RefactorProject
{
    private readonly Dictionary<string, SyntaxTree> _trees;
    private readonly Dictionary<string, string> _generated = new(StringComparer.OrdinalIgnoreCase);

    internal CSharpCompilation Original { get; }
    public CompilationSnapshot Snapshot { get; private set; }
    public string Incomplete { get; }
    public List<string> VisualBasicFiles { get; }
    public string Root { get; }

    internal RefactorProject(CSharpCompilation original, string root, string incomplete, List<string> visualBasicFiles)
    {
        Original = original;
        Snapshot = new CompilationSnapshot(original);
        Root = root;
        Incomplete = incomplete;
        VisualBasicFiles = visualBasicFiles;
        _trees = original.SyntaxTrees.Where(tree => tree.FilePath.Length > 0)
            .ToDictionary(tree => tree.FilePath, StringComparer.OrdinalIgnoreCase);
    }

    public static ProjectLoadResult Load(
        string path,
        List<string> references,
        SourceScope scope = SourceScope.Checkout,
        ProjectLoadOptions? options = null)
    {
        try
        {
            var sources = options?.Sources ?? new SourceCompilation();
            var load = sources.Create(path, scope, options?.ExcludeTests == true);
            if (load.Compilation is not { } compilation)
            {
                return new ProjectLoadResult { Error = load.Error };
            }

            var assemblies = new List<PortableExecutableReference>();
            foreach (var reference in references.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var local = Path.GetFullPath(reference);
                if (local.StartsWith(@"\\", StringComparison.Ordinal) || !local.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(local))
                {
                    return new ProjectLoadResult { Error = $"Choose an existing local assembly for --reference. Review '{reference}'." };
                }

                // Read the assembly metadata without executing code from the target project
                var metadata = MetadataReference.CreateFromFile(local);
                assemblies.Add(metadata);
            }

            // Bind a supplied targeting pack in isolation, without any host runtime assemblies
            compilation = options?.ReplaceFramework == true
                ? compilation.WithReferences(assemblies)
                : compilation.AddReferences(assemblies);
            foreach (var metadata in assemblies)
            {
                if (compilation.GetAssemblyOrModuleSymbol(metadata) is not IAssemblySymbol)
                {
                    return new ProjectLoadResult { Error = $"Cannot resolve managed assembly '{metadata.FilePath}'." };
                }
            }

            var root = Path.GetFullPath(path);
            var project = new RefactorProject(compilation, root, load.Incomplete, load.VisualBasicFiles);
            return new ProjectLoadResult { Project = project };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or BadImageFormatException or XmlException)
        {
            return new ProjectLoadResult { Error = $"Search incomplete. {exception.Message}" };
        }
    }

    public SyntaxTree? Find(string path)
    {
        var fullPath = Path.GetFullPath(path, Root);
        return _trees.GetValueOrDefault(fullPath);
    }

    public string Change(SourceChanges changes)
    {
        // Prepare independent trees together, then check them in the original edit order
        var edits = changes.Files.Keys.Select(tree => new EditedTree(tree)).ToList();
        var failures = SourceFiles.AnalyzeInParallel(edits.Count, index =>
        {
            var edit = edits[index];
            edit.Apply(changes.Files[edit.Original]);
        });

        return ApplyTrees(edits, failures);
    }

    public string ApplyTrees(IReadOnlyList<EditedTree> edits, Exception?[]? failures = null)
    {
        var replacements = new Dictionary<SyntaxTree, SyntaxTree>(edits.Count);
        for (var index = 0; index < edits.Count; index++)
        {
            if (failures?[index] is { } failure)
            {
                return $"Cannot complete refactoring. {failure.Message}";
            }

            var edit = edits[index];
            var next = edit.Updated;
            if (next.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error) is { } error)
            {
                return $"Invalid C# edit. {error}";
            }

            replacements.Add(edit.Original, next);
        }

        var updated = CompilationTrees.Replace(Snapshot.Compilation, replacements);
        foreach (var pair in replacements)
        {
            _trees[pair.Key.FilePath] = pair.Value;
        }

        Snapshot = new CompilationSnapshot(updated);
        return string.Empty;
    }

    internal bool TryAcceptEdits(RefactorProject staged)
    {
        // Only adopt replacements checked against this exact compilation. Generated paths belong to their creator
        if (staged.Original != Snapshot.Compilation || staged._generated.Count > 0 || staged._trees.Count != _trees.Count)
        {
            return false;
        }

        foreach (var pair in staged._trees)
        {
            _trees[pair.Key] = pair.Value;
        }

        Snapshot = staged.Snapshot;
        return true;
    }

    public string Generate(string owner, string path, string source)
    {
        if (_trees.ContainsKey(path) || Path.Exists(path) || _generated.ContainsKey(owner) || _generated.ContainsValue(owner))
        {
            return $"Choose an unused destination beside the original source. Review '{path}'.";
        }

        var tree = CSharpSyntaxTree.ParseText(source, path: path);
        var updated = Snapshot.Compilation.AddSyntaxTrees(tree);
        Snapshot = new CompilationSnapshot(updated);
        _trees.Add(path, tree);
        _generated.Add(owner, path);
        return string.Empty;
    }

    public string Validate()
    {
        return Validate(Snapshot.Compilation, requireClean: false);
    }

    internal string Validate(CSharpCompilation updated, bool requireClean)
    {
        if (Incomplete.Length > 0)
        {
            return Incomplete;
        }

        if (!requireClean)
        {
            return CompilerCheck.NewErrors(Original, updated);
        }

        var failure = CompilerDiagnostics.Errors(updated).FirstOrDefault();
        return failure == null ? string.Empty : $"Cannot verify the edited C# project. {failure} No files written.";
    }

    public List<PlannedSourceEdit> Plans()
    {
        var planSourceEdit = new SourceEditPlanner();
        var planExtraction = new PlanFileExtractionUseCase(planSourceEdit);
        return Original.AnalyzeFiles(tree => PlanFile(tree, planSourceEdit, planExtraction))
            .OfType<PlannedSourceEdit>()
            .ToList();
    }

    private PlannedSourceEdit? PlanFile(
        SyntaxTree original,
        SourceEditPlanner planSourceEdit,
        PlanFileExtractionUseCase planExtraction)
    {
        var hasDestination = _generated.TryGetValue(original.FilePath, out var destination);
        if (!_trees.TryGetValue(original.FilePath, out var next) || original == next && !hasDestination)
        {
            return null;
        }

        var source = original.GetText().ToString();
        var updated = next.GetText().ToString();
        if (source == updated && !hasDestination)
        {
            return null;
        }

        var content = new SourceEditContent { RemainingSource = updated };
        if (destination != null)
        {
            var fileName = Path.GetFileNameWithoutExtension(destination);
            var generatedSource = _trees[destination].GetText().ToString();
            content.Sources.Add(fileName, generatedSource);
        }

        SourceEditContent Plan(string current) => current == source
            ? content
            : new SourceEditContent { Error = "Source changed during lookup. Retry the request." };

        if (content.Sources.Count == 0)
        {
            return planSourceEdit.Plan(original.FilePath, Plan);
        }

        var extraction = new FileExtractionRequest
        {
            SourcePath = original.FilePath,
            Names = content.Sources.Keys.ToList(),
            DeclarationKind = "interface",
        };
        var plan = planExtraction.Execute(extraction, Plan);
        if (plan.Error.Length == 0 && source == updated)
        {
            // A new sibling can use an existing file for its location and encoding without replacing it
            plan.CreateDestinationsOnly = true;
            plan.PreviewPaths.Remove(plan.SourcePath);
        }

        return plan;
    }
}
