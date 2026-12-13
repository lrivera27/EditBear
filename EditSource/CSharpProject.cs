using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class CSharpProject
{
    internal static IEnumerable<FileInfo> Files(string directory)
    {
        return SourceFiles.Enumerate(new DirectoryInfo(directory));
    }

    internal static bool TryParse(
        string source,
        string path,
        out CompilationUnitSyntax root,
        out string error)
    {
        if (!CSharpMethod.TryParse(source, out root, out error, path))
        {
            error = $"{path}: {error}";
            return false;
        }

        if (root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(item => item.Alias != null || item.StaticKeyword.RawKind != 0))
        {
            error = $"Review alias or static import in '{path}'.";
            return false;
        }

        return true;
    }

    internal static bool SameNamespace(SyntaxNode first, SyntaxNode second)
    {
        static IEnumerable<string> Names(SyntaxNode node) =>
            node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(item => item.Name.ToString());

        return Names(first).SequenceEqual(Names(second));
    }

    internal static PlannedSourceEdit PlanFile(
        SyntaxTree tree,
        List<TextChange> changes,
        Func<string, SourceEditContent>? finish = null)
    {
        var original = tree.GetText();
        return new PlanSourceEditUseCase().Execute(tree.FilePath, source =>
        {
            if (source != original.ToString())
            {
                return new SourceEditContent { Error = "Source changed during lookup. Retry the request." };
            }

            var updated = original.WithChanges(changes.OrderBy(change => change.Span.Start)).ToString();
            if (finish != null)
            {
                return finish(updated);
            }

            return CSharpMethod.TryParse(updated, out _, out var error)
                ? new SourceEditContent { RemainingSource = updated }
                : new SourceEditContent { Error = error };
        });
    }
}
