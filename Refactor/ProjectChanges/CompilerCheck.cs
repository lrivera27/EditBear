using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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
                return $"New C# compiler error. {error} No files written.";
            }

            existing[key] = remaining - 1;
        }

        return string.Empty;
    }

    private static string Key(Diagnostic diagnostic)
    {
        return $"{diagnostic.Location.SourceTree?.FilePath}\0{diagnostic.Id}\0{diagnostic.GetMessage()}";
    }
}
