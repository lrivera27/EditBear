using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Rename.ApplyRename;

internal class ApplyRenameUseCase
{
    public FileEditResult Execute(SymbolResolution resolution, string newName, bool preview)
    {
        var error = Validate(resolution, newName);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        var plans = new List<PlannedSourceEdit>();
        var updated = resolution.Compilation;
        var replacements = new Dictionary<SyntaxToken, SyntaxToken>();
        var occurrences = resolution.Declarations.Keys.Concat(resolution.References.Keys).ToLookup(token => token.SyntaxTree!);
        foreach (var tree in resolution.Compilation.SyntaxTrees)
        {
            var tokens = occurrences[tree].OrderBy(token => token.SpanStart).ToList();
            if (tokens.Count == 0)
            {
                continue;
            }

            var changes = tokens.Select(token => new TextChange(token.Span, newName)).ToList();
            var plan = CSharpProject.PlanFile(tree, changes, text => new SourceEditContent { RemainingSource = text });
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }

            // Reparse the exact proposed source and track each identifier as earlier edits shift its position
            var rewritten = tree.WithChangedText(SourceText.From(plan.Content.RemainingSource));
            var root = rewritten.GetRoot();
            if (root.ContainsDiagnostics && root.GetDiagnostics().Any(item => item.Severity == DiagnosticSeverity.Error))
            {
                return new FileEditResult { Error = $"Rename would invalidate the syntax in '{tree.FilePath}'." };
            }

            var offset = 0;
            foreach (var token in tokens)
            {
                var replacement = root.FindToken(token.SpanStart + offset);
                if (replacement.ValueText != newName || replacement.SpanStart != token.SpanStart + offset)
                {
                    return new FileEditResult { Error = $"Rename would change the syntax in '{tree.FilePath}'." };
                }

                replacements.Add(token, replacement);
                offset += newName.Length - token.Span.Length;
            }

            updated = updated.ReplaceSyntaxTree(tree, rewritten);
            plans.Add(plan);
        }

        var conflict = CheckBindings(resolution, updated, replacements);
        if (conflict.Length > 0)
        {
            return new FileEditResult { Error = conflict };
        }

        return new ApplyFileEditsUseCase().Execute(plans, preview);
    }

    private static string Validate(SymbolResolution resolution, string newName)
    {
        if (resolution.Incomplete.Length > 0)
        {
            return resolution.Incomplete;
        }

        if (resolution.RenameRestriction.Length > 0)
        {
            return resolution.RenameRestriction;
        }

        var target = resolution.Target;
        if (!SyntaxFacts.IsValidIdentifier(newName) || SyntaxFactory.ParseToken(newName).ValueText != newName
            || SyntaxFacts.GetKeywordKind(newName) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(newName) != SyntaxKind.None
            || target is not INamedTypeSymbol && (CSharpMethod.IsImplicitName(newName) || CSharpMethod.IsImplicitName(target.Name)))
        {
            return "Choose non-special C# member names and a valid new identifier.";
        }

        if (target is INamedTypeSymbol && (target.Name.EndsWith("Attribute", StringComparison.Ordinal)
            || newName.EndsWith("Attribute", StringComparison.Ordinal)))
        {
            return "Attribute shorthand is outside the supported rename scope.";
        }

        if (target is IPropertySymbol or IFieldSymbol && (IsPatternMember(target.Name) || IsPatternMember(newName)))
        {
            return "Review potential implicit uses of this member before renaming.";
        }

        // Inferred names would silently change the shape of the caller's result
        if (target is IPropertySymbol or IFieldSymbol && resolution.References.Keys.Any(InfersName))
        {
            return "Give projected properties and tuple elements explicit names before renaming.";
        }

        foreach (var tree in resolution.Compilation.SyntaxTrees)
        {
            if (tree.GetRoot().DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == newName))
            {
                return $"Review existing identifier '{newName}' in '{tree.FilePath}'.";
            }
        }

        return string.Empty;
    }

    private static bool IsPatternMember(string name)
    {
        return name is "Length" or "Count" or "Current" or "IsCompleted";
    }

    private static bool InfersName(SyntaxToken token)
    {
        var name = token.Parent;
        var expression = name?.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
        return expression?.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }

    private static string CheckBindings(
        SymbolResolution resolution,
        CSharpCompilation updated,
        Dictionary<SyntaxToken, SyntaxToken> replacements)
    {
        // Reuse each method body binding when many calls share a file
        var models = replacements.Values.Select(token => token.SyntaxTree!).Distinct()
            .ToDictionary(tree => tree, tree => updated.GetSemanticModel(tree));
        var renamed = new Dictionary<ISymbol, ISymbol>(SymbolEqualityComparer.Default);
        foreach (var declaration in resolution.Declarations)
        {
            var token = replacements[declaration.Key];
            var symbol = models[token.SyntaxTree!].GetDeclaredSymbol(token.Parent!);
            if (symbol == null || symbol.Kind != declaration.Value.Kind)
            {
                return $"Review renamed declaration in '{token.SyntaxTree!.FilePath}'.";
            }

            renamed[declaration.Value] = MemberFamily.Definition(symbol);
        }

        foreach (var reference in resolution.References)
        {
            var token = replacements[reference.Key];
            var model = models[token.SyntaxTree!];
            var bound = token.Parent is SimpleNameSyntax name ? MemberFamily.BoundSymbol(model.GetSymbolInfo(name)) : null;
            if (bound == null || !renamed.TryGetValue(reference.Value, out var expected)
                || !SymbolEqualityComparer.Default.Equals(MemberFamily.Definition(bound), expected))
            {
                var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                return $"Rename would change binding at {token.SyntaxTree!.FilePath}:{line}.";
            }
        }

        return string.Empty;
    }
}
