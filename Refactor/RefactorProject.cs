using System.Xml;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactor;

internal class RefactorProject
{
    private readonly CSharpCompilation _original;
    private readonly Dictionary<string, SyntaxTree> _trees;
    private readonly Dictionary<string, string> _generated = new(StringComparer.OrdinalIgnoreCase);

    public CSharpCompilation Compilation { get; private set; }
    public string Incomplete { get; }
    public List<string> VisualBasicFiles { get; }
    public string Root { get; }

    private RefactorProject(CSharpCompilation original, string root, string incomplete, List<string> visualBasicFiles)
    {
        _original = original;
        Compilation = original;
        Root = root;
        Incomplete = incomplete;
        VisualBasicFiles = visualBasicFiles;
        _trees = original.SyntaxTrees.Where(tree => tree.FilePath.Length > 0)
            .ToDictionary(tree => tree.FilePath, StringComparer.OrdinalIgnoreCase);
    }

    public static RefactorProject? Load(string path, List<string> references, out string error)
    {
        try
        {
            var legacy = new List<string>();
            var compilation = SourceCompilation.Create(path, legacy, out error, out var incomplete);
            if (compilation == null)
            {
                return null;
            }

            foreach (var reference in references.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var local = Path.GetFullPath(reference);
                if (local.StartsWith(@"\\", StringComparison.Ordinal) || !local.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(local))
                {
                    error = $"Choose an existing local assembly for --reference. Review '{reference}'.";
                    return null;
                }

                // Read the assembly metadata without executing code from the target project
                var metadata = MetadataReference.CreateFromFile(local);
                compilation = compilation.AddReferences(metadata);
                if (compilation.GetAssemblyOrModuleSymbol(metadata) is not IAssemblySymbol)
                {
                    error = $"Cannot resolve managed assembly '{reference}'.";
                    return null;
                }
            }

            return new RefactorProject(compilation, Path.GetFullPath(path), incomplete, legacy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or BadImageFormatException or XmlException)
        {
            error = $"Search incomplete. {exception.Message}";
            return null;
        }
    }

    public SyntaxTree? Find(string path)
    {
        return _trees.GetValueOrDefault(Path.GetFullPath(path, Root));
    }

    public string Change(SourceChanges changes)
    {
        var updated = Compilation;
        foreach (var file in changes.Files)
        {
            var tree = file.Key;
            var text = tree.GetText().WithChanges(file.Value);
            var next = tree.WithChangedText(text);
            if (next.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error) is { } error)
            {
                return $"Invalid C# edit. {error}";
            }

            updated = updated.ReplaceSyntaxTree(tree, next);
            _trees[tree.FilePath] = next;
        }

        Compilation = updated;
        return string.Empty;
    }

    public string Generate(string owner, string path, string source)
    {
        if (_trees.ContainsKey(path) || Path.Exists(path) || _generated.ContainsKey(owner) || _generated.ContainsValue(owner))
        {
            return $"Choose an unused destination beside the original source. Review '{path}'.";
        }

        var tree = CSharpSyntaxTree.ParseText(source, path: path);
        Compilation = Compilation.AddSyntaxTrees(tree);
        _trees.Add(path, tree);
        _generated.Add(owner, path);
        return string.Empty;
    }

    public string Validate()
    {
        if (Incomplete.Length > 0)
        {
            return Incomplete;
        }

        return CompilerCheck.NewErrors(_original, Compilation);
    }

    public List<PlannedSourceEdit> Plans()
    {
        var plans = new List<PlannedSourceEdit>();
        foreach (var original in _original.SyntaxTrees)
        {
            if (!_trees.TryGetValue(original.FilePath, out var next) || original == next)
            {
                continue;
            }

            var source = original.GetText().ToString();
            var updated = next.GetText().ToString();
            if (source == updated && !_generated.ContainsKey(original.FilePath))
            {
                continue;
            }

            var content = new SourceEditContent { RemainingSource = updated };
            if (_generated.TryGetValue(original.FilePath, out var destination))
            {
                content.Sources.Add(Path.GetFileNameWithoutExtension(destination), _trees[destination].GetText().ToString());
            }

            SourceEditContent Plan(string current) => current == source
                ? content
                : new SourceEditContent { Error = "Source changed during lookup. Retry the request." };

            if (content.Sources.Count == 0)
            {
                plans.Add(new PlanSourceEditUseCase().Execute(original.FilePath, Plan));
                continue;
            }

            var extraction = new FileExtractionRequest
            {
                SourcePath = original.FilePath,
                Names = content.Sources.Keys.ToList(),
                DeclarationKind = "interface",
            };
            plans.Add(new PlanFileExtractionUseCase().Execute(extraction, Plan));
        }

        return plans;
    }
}
