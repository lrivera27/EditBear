using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactor;

internal static class BindingCheck
{
    // A competing overload or a hidden member can compile and still call the wrong declaration
    public static string Verify(
        CompilationSnapshot original,
        RefactorProject project,
        SourceChanges changes,
        List<string> names)
    {
        var identifiers = names.ToHashSet(StringComparer.Ordinal);
        var positions = changes.Files.ToDictionary(file => file.Key, file => new PositionMap(file.Value));
        project.Snapshot.PrepareDeclarations(changes.Files.Count);
        var errors = original.Compilation.AnalyzeFiles(CheckFile);
        return errors.FirstOrDefault(error => error.Length > 0) ?? string.Empty;

        string CheckFile(SyntaxTree tree)
        {
            if (tree.FilePath.Length == 0)
            {
                return string.Empty;
            }

            var oldModel = (SemanticModel?)null;
            var newModel = (SemanticModel?)null;
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (!identifiers.Contains(name.Identifier.ValueText) || name.Parent is NameEqualsSyntax { Parent: UsingDirectiveSyntax })
                {
                    continue;
                }

                var position = Map(tree, name.SpanStart);
                if (position < 0)
                {
                    // Removed arguments have no reference in the new tree
                    continue;
                }

                oldModel ??= original.GetSemanticModel(tree);
                if (newModel == null)
                {
                    var updatedTree = project.Find(tree.FilePath);
                    if (updatedTree == null)
                    {
                        return $"Cannot verify binding in '{tree.FilePath}'.";
                    }

                    newModel = project.Snapshot.GetSemanticModel(updatedTree);
                }

                var originalInfo = oldModel.GetSymbolInfo(name);
                var before = MemberFamily.BoundSymbol(originalInfo);
                var current = newModel.SyntaxTree.GetRoot().FindToken(position).Parent as SimpleNameSyntax;
                ISymbol? after = null;
                if (current != null)
                {
                    var updatedInfo = newModel.GetSymbolInfo(current);
                    after = MemberFamily.BoundSymbol(updatedInfo);
                }

                if (!SameBinding(before, after))
                {
                    var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    return $"Edit would change binding at {tree.FilePath}:{line}.";
                }
            }

            return string.Empty;
        }

        int Map(SyntaxTree tree, int position)
        {
            return positions.TryGetValue(tree, out var map) ? map.Translate(position) : position;
        }

        bool SameBinding(ISymbol? first, ISymbol? second)
        {
            if (first == null || second == null)
            {
                return first == null && second == null;
            }

            var oldSymbol = MemberFamily.Definition(first);
            var newSymbol = MemberFamily.Definition(second);
            if (oldSymbol.Kind != newSymbol.Kind)
            {
                return false;
            }

            var location = oldSymbol.Locations.FirstOrDefault(site => site.IsInSource);
            if (location?.SourceTree == null)
            {
                return SymbolEqualityComparer.Default.Equals(oldSymbol, newSymbol);
            }

            var expected = Map(location.SourceTree, location.SourceSpan.Start);
            return newSymbol.Locations.Any(site => site.SourceTree?.FilePath == location.SourceTree.FilePath
                && site.SourceSpan.Start == expected);
        }
    }
}
