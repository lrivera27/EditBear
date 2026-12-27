using System.Text.RegularExpressions;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class RefactoringProject
{
    private readonly Dictionary<SyntaxTree, SemanticModel> models = [];
    private readonly Dictionary<SyntaxTree, string> lineEndings = [];
    private Dictionary<string, SyntaxTree>? filesByPath;
    private List<INamedTypeSymbol>? declaredTypes;

    public required List<CSharpCompilation> Compilations { get; init; }
    public CSharpCompilation Compilation => Compilations.Single();
    public IEnumerable<SyntaxTree> Trees => Compilations.SelectMany(project => project.SyntaxTrees);
    public required string Root { get; init; }
    public required List<SourceChange> Files { get; init; }
    public required List<string> VisualBasic { get; init; }

    public SemanticModel Model(SyntaxTree tree)
    {
        if (models.TryGetValue(tree, out var existing))
            return existing;

        var owner = Compilations.First(project => project.ContainsSyntaxTree(tree));
        var model = owner.GetSemanticModel(tree);
        models.Add(tree, model);

        return model;
    }

    public IEnumerable<INamedTypeSymbol> Types()
    {
        return declaredTypes ??= Trees
            .SelectMany(Declarations)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .ToList();
    }

    private IEnumerable<INamedTypeSymbol> Declarations(SyntaxTree tree)
    {
        var model = Model(tree);

        return tree
            .GetRoot()
            .DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .Select(node => model.GetDeclaredSymbol(node))
            .OfType<INamedTypeSymbol>();
    }

    public List<INamedTypeSymbol> Owners(string name)
    {
        return Types()
            .Where(type =>
            {
                var simpleGeneric = type.IsGenericType && type.ContainingType == null;

                return type.Name == name || type.ToDisplayString() == name ||
                    simpleGeneric && $"{type.ContainingNamespace}.{type.Name}" == name;
            })
            .ToList();
    }

    public bool PossibleVisualBasicUse(string name)
    {
        var escaped = Regex.Escape(name);
        var declaration = $@"(?im)^\s*(?:(?:Public|Private|Friend|Protected|Shared|Async)\s+)*(?:Sub|Function)\s+\[?{escaped}\b";

        foreach (var text in VisualBasic)
        {
            var tree = Microsoft.CodeAnalysis.VisualBasic.VisualBasicSyntaxTree.ParseText(text);
            var root = tree.GetRoot();
            var comments = root
                .DescendantTrivia()
                .Where(trivia => trivia.RawKind == (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.CommentTrivia);
            var code = root
                .ReplaceTrivia(comments, (_, _) => default)
                .ToFullString();
            var remainder = Regex.Replace(code, declaration, "");

            if (Regex.IsMatch(remainder, $@"(?i)\b{escaped}\b"))
                return true;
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

        // Whole-file edit batches share a lookup for this compilation only
        filesByPath ??= Trees
            .Where(tree => tree.FilePath.Length > 0)
            .ToDictionary(tree => tree.FilePath, SourcePaths.Comparer);

        return filesByPath.GetValueOrDefault(path);
    }

    public Result<SourceChange> CreateFile(string path, string text, string? source = null)
    {
        var planned = Files.Any(file => string.Equals(file.Path, path, SourcePaths.Comparison));

        if (Path.Exists(path) || planned)
            return new Result<SourceChange>.Failure($"Destination already exists: {path}");

        // A file created by an earlier step has no on-disk bytes of its own yet
        var origin = Files.FirstOrDefault(file => string.Equals(file.Path, source, SourcePaths.Comparison));
        var encodingSource = origin is { Original: null } ? origin.EncodingSource : source;
        var file = new SourceChange { Path = path, Text = text, EncodingSource = encodingSource };

        return new Result<SourceChange>.Success(file);
    }

    public string Newline(SyntaxNode node)
    {
        var tree = node.SyntaxTree;

        if (lineEndings.TryGetValue(tree, out var existing))
            return existing;

        var text = tree
            .GetText()
            .ToString();
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        lineEndings.Add(tree, newline);

        return newline;
    }
}
