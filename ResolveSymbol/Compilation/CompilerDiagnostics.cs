using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal static class CompilerDiagnostics
{
    public static List<Diagnostic> Errors(CSharpCompilation compilation, bool includeReferenceConflicts = false)
    {
        var errors = new List<Diagnostic>();
        foreach (var diagnostic in compilation.GetDiagnostics())
        {
            var conflict = includeReferenceConflicts && diagnostic.Id is "CS0436" or "CS1685";
            if (diagnostic.Severity == DiagnosticSeverity.Error || conflict)
            {
                errors.Add(diagnostic);
            }
        }

        if (errors.Count < 2)
        {
            return errors;
        }

        // Parallel binding can finish in any order. Keep project diagnostics first, then follow source order
        var positions = new Dictionary<SyntaxTree, int>();
        foreach (var tree in compilation.SyntaxTrees)
        {
            positions.Add(tree, positions.Count);
        }

        return errors.OrderBy(item => item.Location.SourceTree is { } tree ? positions.GetValueOrDefault(tree, int.MaxValue) : -1)
            .ThenBy(item => item.Location.SourceSpan.Start)
            .ThenBy(item => item.Location.SourceSpan.Length)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.GetMessage(), StringComparer.Ordinal)
            .ToList();
    }
}
