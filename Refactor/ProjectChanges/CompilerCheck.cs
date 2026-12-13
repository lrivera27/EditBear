using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactor;

internal static class CompilerCheck
{
    public static string NewErrors(CSharpCompilation original, CSharpCompilation updated)
    {
        var errors = updated.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count == 0)
        {
            return string.Empty;
        }

        // Loose source trees may already have missing package references. Count each diagnostic once
        var existing = original.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error)
            .GroupBy(Key).ToDictionary(group => group.Key, group => group.Count());
        foreach (var error in errors)
        {
            var key = Key(error);
            if (!existing.TryGetValue(key, out var remaining) || remaining == 0)
            {
                var hint = ReferenceHint(error, errors);
                return $"New C# compiler error. {error} No files written.{hint}";
            }

            existing[key] = remaining - 1;
        }

        return string.Empty;
    }

    public static string ReferenceHint(Diagnostic error, IEnumerable<Diagnostic> diagnostics)
    {
        // A missing name alone can be a typo. An unresolved import in the same file is a stronger signal
        var missingImport = error.Id == "CS0103" && diagnostics.Any(item =>
            item.Location.SourceTree == error.Location.SourceTree && IsUnresolvedImport(item));
        if (!missingImport && error.Id is not ("CS0012" or "CS0234" or "CS0246" or "CS1069"))
        {
            return string.Empty;
        }

        return " If this type comes from a trusted local DLL, put --reference Library.dll before the command, after --summary if used.";
    }

    private static bool IsUnresolvedImport(Diagnostic diagnostic)
    {
        if (diagnostic.Id is not ("CS0234" or "CS0246") || diagnostic.Location.SourceTree is not { } tree)
        {
            return false;
        }

        var node = tree.GetRoot().FindNode(diagnostic.Location.SourceSpan);
        return node.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null;
    }

    private static string Key(Diagnostic diagnostic)
    {
        return $"{diagnostic.Location.SourceTree?.FilePath}\0{diagnostic.Id}\0{diagnostic.GetMessage()}";
    }
}
