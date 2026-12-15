using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.MoveType;

internal class MoveDocument(SemanticModel model, MoveProject owner, bool moving)
{
    private readonly List<TextChange> _changes = [];
    private readonly Dictionary<SimpleNameSyntax, ISymbol> _bindings = [];
    private readonly List<UsingDirectiveSyntax> _oldImports = [];
    private readonly HashSet<string> _imports = [];
    private bool _needsOld;
    private bool _needsNew;
    private bool _oldDisappears;
    private PositionMap _positions = new([]);
    private SyntaxTree _updated = model.SyntaxTree;

    public SyntaxTree Original { get; } = model.SyntaxTree;

    public string Analyze(TypeMove move)
    {
        var root = Original.GetCompilationUnitRoot();
        if (moving && root.Members is [BaseNamespaceDeclarationSyntax declaration])
        {
            if (root.Usings.Any(directive => directive.GlobalKeyword != default))
            {
                return "Cannot move global imports.";
            }

            if (move.OriginalNamespace != move.NewNamespace)
            {
                Replace(declaration.Name, move.NewNamespace);
            }
        }

        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            if (directive.Name == null || model.GetSymbolInfo(directive.Name).Symbol is not INamespaceSymbol space)
            {
                continue;
            }

            var name = space.ToDisplayString();
            if (name == move.OriginalNamespace)
            {
                _oldImports.Add(directive);
                _oldDisappears = space.GetMembers().ToList() is [var only] && IsTarget(only, move);
            }

            if (directive.Alias == null && directive.Parent == root)
            {
                _imports.Add(name);
            }
        }

        foreach (var name in root.DescendantNodes(descendIntoTrivia: true).OfType<SimpleNameSyntax>())
        {
            var info = model.GetSymbolInfo(name);
            var symbol = MemberFamily.BoundSymbol(info);
            if (symbol == null || symbol is INamespaceSymbol)
            {
                continue;
            }

            var member = MemberFamily.Definition(symbol);
            _bindings.Add(name, member);
            var type = member as INamedTypeSymbol ?? member.ContainingType;
            while (type?.ContainingType != null)
            {
                type = type.ContainingType;
            }

            var moved = type != null && IsTarget(type, move);
            move.TrackDependency(owner, member, moving, moved);
            if (!moved)
            {
                if (type?.ContainingNamespace.ToDisplayString() == move.OriginalNamespace)
                {
                    _needsOld = true;
                }

                continue;
            }

            if (!moving)
            {
                owner.UsesMovedType = true;
            }

            if (move.OriginalNamespace == move.NewNamespace)
            {
                continue;
            }

            if (IsTarget(member, move) && !name.IsVar && model.GetAliasInfo(name) == null)
            {
                var qualifier = Qualifier(name);
                if (qualifier != null)
                {
                    var global = qualifier.GetFirstToken().IsKind(SyntaxKind.GlobalKeyword);
                    Replace(qualifier, global ? "global::" + move.NewNamespace : move.NewNamespace);
                }
                else if (!moving)
                {
                    _needsNew = true;
                }
            }
            else if (symbol is IMethodSymbol { ReducedFrom: not null })
            {
                _needsNew = true;
            }
        }

        return string.Empty;
    }

    private static bool IsTarget(ISymbol symbol, TypeMove move)
    {
        return symbol is INamedTypeSymbol type
            && type.OriginalDefinition.Locations.Any(location => location.SourceTree == move.Symbol.Locations[0].SourceTree
                && location.SourceSpan == move.Symbol.Locations[0].SourceSpan);
    }

    private static SyntaxNode? Qualifier(SimpleNameSyntax name)
    {
        return name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            NameMemberCrefSyntax { Parent: QualifiedCrefSyntax cref } when cref.Member == name.Parent => cref.Container,
            _ => null,
        };
    }

    public string Rewrite(TypeMove move, PlannedSourceEdit removal, List<PlannedSourceEdit> plans)
    {
        if (move.OriginalNamespace != move.NewNamespace)
        {
            UpdateImports(move);
        }

        if (!moving && _changes.Count == 0)
        {
            return string.Empty;
        }

        var root = Original.GetRoot();
        foreach (var change in _changes)
        {
            if (root.DescendantTrivia(change.Span).Any(trivia => change.Span.Contains(trivia.Span)
                && !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
            {
                return $"Move would discard a comment or directive in {Original.FilePath}.";
            }
        }

        var bytes = moving ? removal.OriginalBytes : File.ReadAllBytes(Original.FilePath);
        var text = Original.GetText();
        if (FileContent.Decode(bytes) != text.ToString())
        {
            return $"'{Original.FilePath}' changed during the move.";
        }

        _positions = new PositionMap(_changes);
        var updated = text.WithChanges(_changes);
        var path = moving ? removal.Destinations.Single() : Original.FilePath;
        _updated = CSharpSyntaxTree.ParseText(updated, path: path);
        if (moving)
        {
            var encoding = FileContent.GetSourceEncoding(bytes);
            removal.DestinationBytes = FileContent.Encode(updated.ToString(), encoding);
            move.Transfer(Original, _updated);
        }
        else
        {
            var plan = MoveProject.Replacement(path, bytes, updated.ToString());
            plans.Add(plan);
            owner.Compilation = owner.Compilation.ReplaceSyntaxTree(Original, _updated);
        }

        return string.Empty;
    }

    private void UpdateImports(TypeMove move)
    {
        var addNew = _needsNew && !_imports.Contains(move.NewNamespace);
        foreach (var directive in _oldImports)
        {
            if (!_oldDisappears && (_needsOld || !owner.UsesMovedType || owner.NeedsSource || directive.GlobalKeyword != default))
            {
                continue;
            }

            if (addNew && directive.Alias == null && directive.Name != null)
            {
                Replace(directive.Name, move.NewNamespace);
                addNew = false;
            }
            else
            {
                Replace(directive, string.Empty);
            }
        }

        if (addNew)
        {
            AddImport(move.NewNamespace);
        }

        if (moving && _needsOld && !_imports.Contains(move.OriginalNamespace))
        {
            AddImport(move.OriginalNamespace);
        }
    }

    private void AddImport(string name)
    {
        var root = Original.GetCompilationUnitRoot();
        var position = root.Usings.LastOrDefault()?.FullSpan.End ?? root.Externs.LastOrDefault()?.FullSpan.End ?? 0;
        var insertion = new TextSpan(position, 0);
        var newline = FileContent.GetLineBreak(Original.GetText().ToString());
        _changes.Add(new TextChange(insertion, $"using {name};{newline}"));
    }

    private void Replace(SyntaxNode node, string replacement)
    {
        _changes.Add(new TextChange(node.Span, replacement));
    }

    public string Verify(Dictionary<SyntaxTree, MoveDocument> documents)
    {
        var updatedModel = owner.Compilation.GetSemanticModel(_updated);
        var root = _updated.GetRoot();
        foreach (var binding in _bindings)
        {
            var position = _positions.Translate(binding.Key.SpanStart);
            var name = root.FindToken(position, findInsideTrivia: true).Parent as SimpleNameSyntax;
            var current = name == null ? null : MemberFamily.BoundSymbol(updatedModel.GetSymbolInfo(name));
            if (current == null || !SameDefinition(binding.Value, MemberFamily.Definition(current), documents))
            {
                var line = binding.Key.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                return $"Move would change binding at {Original.FilePath}:{line}.";
            }
        }

        return string.Empty;
    }

    private static bool SameDefinition(ISymbol before, ISymbol after, Dictionary<SyntaxTree, MoveDocument> documents)
    {
        var location = before.Locations.FirstOrDefault(site => site.IsInSource);
        if (location?.SourceTree == null || !documents.TryGetValue(location.SourceTree, out var document))
        {
            return before.Kind == after.Kind && before.ContainingAssembly?.Name == after.ContainingAssembly?.Name
                && before.ToDisplayString() == after.ToDisplayString();
        }

        var expected = document._positions.Translate(location.SourceSpan.Start);
        return before.Kind == after.Kind && after.Locations.Any(site => site.SourceTree == document._updated
            && site.SourceSpan.Start == expected);
    }
}
