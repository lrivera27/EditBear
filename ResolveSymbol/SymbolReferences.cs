using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.ResolveSymbol;

internal static class SymbolReferences
{
    public static void Collect(List<SymbolResolution> targets, bool includeNameOf)
    {
        if (targets.Count == 0)
        {
            return;
        }

        // All selectors share this compilation. Resolve a use once even for related contracts or overloads
        var snapshot = targets[0].Snapshot;
        var names = IndexNames(targets);
        var files = snapshot.Compilation.AnalyzeFiles(tree => InspectFile(tree, snapshot, names, includeNameOf));
        foreach (var file in files)
        {
            foreach (var entry in file)
            {
                var target = entry.Key;
                target.References.AddRange(entry.Value.Tokens);
                if (target.Incomplete.Length == 0)
                {
                    target.Incomplete = entry.Value.Incomplete;
                }
            }
        }
    }

    private static Dictionary<string, List<SymbolResolution>> IndexNames(List<SymbolResolution> targets)
    {
        const string suffix = "Attribute";
        var names = new Dictionary<string, List<SymbolResolution>>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            var name = target.Target.Name;
            Add(name, target);
            if (target.Target is INamedTypeSymbol && name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            {
                Add(name[..^suffix.Length], target);
            }
        }

        return names;

        void Add(string name, SymbolResolution target)
        {
            if (!names.TryGetValue(name, out var matches))
            {
                matches = [];
                names.Add(name, matches);
            }

            matches.Add(target);
        }
    }

    private static Dictionary<SymbolResolution, FileReferences> InspectFile(
        SyntaxTree tree,
        CompilationSnapshot snapshot,
        Dictionary<string, List<SymbolResolution>> names,
        bool includeNameOf)
    {
        var file = new Dictionary<SymbolResolution, FileReferences>();
        var model = (SemanticModel?)null;
        foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var text = name.Identifier.ValueText;
            if (!names.TryGetValue(text, out var targets)
                || name.Parent is NameEqualsSyntax { Parent: UsingDirectiveSyntax or AnonymousObjectMemberDeclaratorSyntax })
            {
                continue;
            }

            model ??= snapshot.GetSemanticModel(tree);
            if (name is IdentifierNameSyntax identifier && model.GetAliasInfo(identifier) != null)
            {
                continue;
            }

            var info = model.GetSymbolInfo(name);
            // A name-only use has no argument to forward, even when it names several overloads
            if (!includeNameOf && info.CandidateReason == CandidateReason.MemberGroup
                && name.Ancestors().OfType<InvocationExpressionSyntax>().Any(node => model.GetOperation(node) is INameOfOperation))
            {
                continue;
            }

            var symbol = MemberFamily.BoundSymbol(info);
            var definition = symbol == null ? null : MemberFamily.Definition(symbol);
            foreach (var target in targets)
            {
                if (text != target.Target.Name && !IsAttributeName(name))
                {
                    continue;
                }

                if (info.CandidateReason == CandidateReason.MemberGroup
                    && !info.CandidateSymbols.Select(MemberFamily.Definition).Any(target.Family.Contains))
                {
                    continue;
                }

                if (definition != null && !target.Family.Contains(definition))
                {
                    continue;
                }

                Record(file, target, name, definition);
            }
        }

        return file;
    }

    private static void Record(
        Dictionary<SymbolResolution, FileReferences> file,
        SymbolResolution target,
        SimpleNameSyntax name,
        ISymbol? definition)
    {
        if (!file.TryGetValue(target, out var hits))
        {
            hits = new FileReferences();
            file.Add(target, hits);
        }

        if (definition != null)
        {
            hits.Tokens.Add(name.Identifier);
            return;
        }

        if (hits.Incomplete.Length == 0)
        {
            var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            hits.Incomplete = $"Review unresolved '{target.Target.Name}' at {name.SyntaxTree.FilePath}:{line}.";
        }
    }

    private static bool IsAttributeName(SimpleNameSyntax name)
    {
        var attribute = name.Ancestors().OfType<AttributeSyntax>().FirstOrDefault();
        return attribute?.Name.Span.End == name.Span.End;
    }
}
