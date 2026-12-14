using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.AddUsing;

internal static class ImportBindings
{
    public static string Verify(
        SemanticModel before,
        RefactorProject project,
        SourceChanges changes,
        List<SimpleNameSyntax> targets,
        INamedTypeSymbol candidate)
    {
        var tree = before.SyntaxTree;
        var updated = project.Find(tree.FilePath);
        if (updated == null)
        {
            return "Cannot verify the updated C# file.";
        }

        var after = project.Snapshot.GetSemanticModel(updated);
        var root = updated.GetRoot();
        var positions = new PositionMap(changes.Files[tree]);
        foreach (var use in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var start = positions.Translate(use.SpanStart);
            if (root.FindToken(start).Parent is not SimpleNameSyntax current)
            {
                return $"Cannot verify '{use.Identifier.ValueText}' after the import.";
            }

            var next = after.GetSymbolInfo(current);
            if (targets.Contains(use))
            {
                if (next.Symbol is not INamedTypeSymbol type || !SameDefinition(candidate, type))
                {
                    return $"Cannot bind every selected use to '{candidate}'.";
                }

                continue;
            }

            // A new namespace can silently select a different extension method or hide a type
            var prior = before.GetSymbolInfo(use);
            if (use is IdentifierNameSyntax { IsVar: true } && prior.Symbol is null or IErrorTypeSymbol
                && next.Symbol is INamedTypeSymbol inferred && SameDefinition(candidate, inferred))
            {
                continue;
            }

            if (prior.CandidateReason != CandidateReason.None || next.CandidateReason != CandidateReason.None
                || !SameDefinition(prior.Symbol, next.Symbol))
            {
                var line = use.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                return $"Cannot preserve binding for '{use.Identifier.ValueText}' on line {line}. Qualify the type instead.";
            }
        }

        return string.Empty;
    }

    private static bool SameDefinition(ISymbol? first, ISymbol? second)
    {
        if (first == null || second == null)
        {
            return first == null && second == null;
        }

        var original = MemberFamily.Definition(first);
        var current = MemberFamily.Definition(second);
        return original.Kind == current.Kind && original.ContainingAssembly?.Identity == current.ContainingAssembly?.Identity
            && original.ToDisplayString() == current.ToDisplayString();
    }
}
