using EditBear.Editing;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class RefactoringPlan
{
    public required CSharpCompilation Compilation { get; set; }
    public required string Root { get; set; }
    public bool Apply { get; set; }
    public List<string> VisualBasic { get; } = [];
    public List<string> Messages { get; } = [];
    public List<string> Summary { get; } = [];
    public List<SourceChange> Files { get; } = [];
    public Dictionary<SyntaxTree, List<TextChange>> Edits { get; } = [];
    public Dictionary<SyntaxTree, SyntaxTree> Updated { get; } = [];
    public List<SyntaxTree> Created { get; } = [];

    private List<INamedTypeSymbol>? _types;
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];

    public SemanticModel Model(SyntaxTree tree)
    {
        if (!_models.TryGetValue(tree, out var model))
        {
            model = Compilation.GetSemanticModel(tree);
            _models.Add(tree, model);
        }

        return model;
    }

    public IEnumerable<INamedTypeSymbol> Types()
    {
        return _types ??= Compilation.SyntaxTrees.SelectMany(tree =>
        {
            var model = Model(tree);
            return tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
                .Select(node => model.GetDeclaredSymbol(node)).OfType<INamedTypeSymbol>();
        }).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
    }

    public List<INamedTypeSymbol> Owners(string name)
    {
        return Types().Where(type => type.Name == name || type.ToDisplayString() == name ||
            type.IsGenericType && type.ContainingType == null && $"{type.ContainingNamespace}.{type.Name}" == name).ToList();
    }

    public bool PossibleVisualBasicUse(string name)
    {
        var escaped = Regex.Escape(name);
        var declaration = $@"(?im)^\s*(?:(?:Public|Private|Friend|Protected|Shared|Async)\s+)*(?:Sub|Function)\s+\[?{escaped}\b";
        foreach (var text in VisualBasic)
        {
            var tree = Microsoft.CodeAnalysis.VisualBasic.VisualBasicSyntaxTree.ParseText(text);
            var root = tree.GetRoot();
            var comments = root.DescendantTrivia().Where(trivia => trivia.RawKind == (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.CommentTrivia);
            var code = root.ReplaceTrivia(comments, (_, _) => default).ToFullString();
            var remainder = Regex.Replace(code, declaration, "");
            if (Regex.IsMatch(remainder, $@"(?i)\b{escaped}\b"))
            {
                return true;
            }
        }

        return false;
    }

    public bool Identifier(string name)
    {
        return Regex.IsMatch(name, @"^[\p{L}_][\p{L}_0-9]*\z") && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;
    }

    public SyntaxTree? Tree(string file)
    {
        var path = Path.GetFullPath(file, Root);
        return Compilation.SyntaxTrees.FirstOrDefault(t => string.Equals(t.FilePath, path, SourcePaths.Comparison));
    }

    public string? Create(string path, string text, string? source = null)
    {
        if (Path.Exists(path) || Files.Any(f => string.Equals(f.Path, path, SourcePaths.Comparison)))
        {
            return $"Destination already exists: {path}";
        }

        Files.Add(new SourceChange { Path = path, Text = text, EncodingSource = source });
        var tree = CSharpSyntaxTree.ParseText(text, path: path);
        Created.Add(tree);
        return null;
    }

    public void Replace(SyntaxNode node, string text)
    {
        Replace(node.SyntaxTree, node.Span, text);
    }

    public void Replace(SyntaxTree tree, TextSpan span, string text)
    {
        if (!Edits.TryGetValue(tree, out var changes))
        {
            changes = [];
            Edits.Add(tree, changes);
        }

        changes.Add(new TextChange(span, text));
    }

    public void Insert(SyntaxNode node, int start, string text)
    {
        var span = new TextSpan(start, 0);
        Replace(node.SyntaxTree, span, text);
    }

    public int Position(SyntaxTree tree, int start)
    {
        if (!Edits.TryGetValue(tree, out var changes))
        {
            return start;
        }

        return start + changes.Where(c => c.Span.End <= start).Sum(c => (c.NewText?.Length ?? 0) - c.Span.Length);
    }

    public string? ResolveEditScope(EditingRequest edit)
    {
        var paths = Files.Select(file => file.Path).ToHashSet(SourcePaths.Comparer);

        foreach (var group in edit.Groups)
        {
            group.Paths = group.Paths.Select(path => Path.GetFullPath(path, Root)).ToList();

            if (!group.Paths.All(paths.Contains))
            {
                return "An edit must stay within the current source scope.";
            }
        }

        return null;
    }

    public string? AcceptEdits(EditingRequest edit)
    {
        _types = null;
        _models.Clear();
        var files = Files.ToDictionary(file => file.Path, SourcePaths.Comparer);
        var sources = Compilation.SyntaxTrees.Where(tree => tree.FilePath.Length > 0).ToList();
        if (files.Count != sources.Count)
        {
            return "An edit must stay within the current source scope.";
        }

        foreach (var tree in sources)
        {
            if (!files.TryGetValue(tree.FilePath, out var file))
            {
                return "Unknown source path.";
            }

            if (tree.GetText().ToString() == file.Text)
            {
                continue;
            }

            var text = SourceText.From(file.Text);
            var updated = tree.WithChangedText(text);
            Compilation = Compilation.ReplaceSyntaxTree(tree, updated);
        }

        var summary = new EditSummary();
        Summary.Add(summary.Describe(edit));
        Messages.AddRange(edit.Messages);

        return null;
    }

    public void Advance()
    {
        _types = null;
        _models.Clear();
        Updated.Clear();
        foreach (var tree in Compilation.SyntaxTrees)
        {
            if (!Edits.TryGetValue(tree, out var changes))
            {
                Updated.Add(tree, tree);
                continue;
            }

            var ordered = changes.OrderBy(c => c.Span.Start).ThenBy(c => c.Span.Length);
            var text = tree.GetText().WithChanges(ordered);
            var updated = tree.WithChangedText(text);
            Updated.Add(tree, updated);
            Compilation = Compilation.ReplaceSyntaxTree(tree, updated);
            var file = Files.Single(f => f.Path == tree.FilePath);
            file.Text = text.ToString();
        }

        Compilation = Compilation.AddSyntaxTrees(Created);
        Created.Clear();
    }

    public string Newline(SyntaxNode node)
    {
        return node.SyntaxTree.GetText().ToString().Contains("\r\n") ? "\r\n" : "\n";
    }
}
