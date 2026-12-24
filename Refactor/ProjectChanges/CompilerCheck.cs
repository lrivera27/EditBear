using EditBear.Reporting;
using EditBear.ResolveSymbol;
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
        var before = new CompilationSnapshot(original);
        var after = new CompilationSnapshot(updated);
        var existing = original.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error)
            .GroupBy(item => Key(before, item)).ToDictionary(group => group.Key, group => group.Count());
        // Show a few independent fixes in one reply, without flooding the agent with repeated diagnostics
        const int maximumExamples = 3;
        var examples = new List<Diagnostic>();
        foreach (var error in errors)
        {
            var key = Key(after, error);
            if (existing.TryGetValue(key, out var remaining) && remaining > 0)
            {
                existing[key] = remaining - 1;
                continue;
            }

            if (examples.Any(item => item.Id == error.Id && item.GetMessage() == error.GetMessage()))
            {
                continue;
            }

            examples.Add(error);
            if (examples.Count == maximumExamples)
            {
                break;
            }
        }

        if (examples.Count == 0)
        {
            return string.Empty;
        }

        var messages = examples.Select(error =>
        {
            var diagnostic = error.ToString();
            return DiagnosticPath.Relative(diagnostic);
        });
        var details = string.Join(Environment.NewLine, messages);
        var hint = examples.Select(error => ReferenceHint(error, errors)).FirstOrDefault(text => text.Length > 0);
        return $"New C# compiler error. {details} No files written.{hint}";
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

    private static string Key(CompilationSnapshot snapshot, Diagnostic diagnostic)
    {
        // Match the declaration across line shifts without hiding an error in another overload
        var location = diagnostic.Location;
        var owner = string.Empty;
        if (location.SourceTree is { } tree)
        {
            var node = tree.GetRoot().FindNode(location.SourceSpan);
            var declaration = node.AncestorsAndSelf().FirstOrDefault(item => item is MemberDeclarationSyntax
                or LocalFunctionStatementSyntax or VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax });
            if (declaration is BaseFieldDeclarationSyntax field)
            {
                declaration = field.Declaration.Variables.FirstOrDefault();
            }

            if (declaration != null)
            {
                var model = snapshot.GetSemanticModel(tree);
                var symbol = model.GetDeclaredSymbol(declaration);
                owner = symbol?.ToDisplayString() ?? string.Empty;
            }
        }

        return $"{location.SourceTree?.FilePath}\0{owner}\0{diagnostic.Id}\0{diagnostic.GetMessage()}";
    }
}
