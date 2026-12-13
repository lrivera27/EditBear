using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal static class SymbolCoverage
{
    public static string Check(
        SymbolResolution result,
        List<INamedTypeSymbol> types,
        HashSet<ISymbol> family,
        List<string> visualBasicFiles,
        string method)
    {
        var target = result.Target;
        var incomplete = result.Incomplete;

        if (target is IMethodSymbol or IPropertySymbol && HasUnknownContract(types, family))
        {
            incomplete = $"Review unresolved base types related to '{target}'.";
        }

        if (incomplete.Length == 0)
        {
            incomplete = DeclarationError(result);
        }

        foreach (var file in visualBasicFiles)
        {
            var source = SourceFiles.Read(file);
            if (VisualBasicSource.MayReferenceMethod(source, method))
            {
                return $"Review possible VB reference in '{file}'. Semantic edits require C# callers.";
            }
        }

        return incomplete;
    }

    private static string DeclarationError(SymbolResolution resolution)
    {
        var owners = resolution.Declarations.Values.Select(member => member as INamedTypeSymbol ?? member.ContainingType)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var owner in owners)
        {
            foreach (var part in owner.DeclaringSyntaxReferences)
            {
                var model = resolution.Snapshot.GetSemanticModel(part.SyntaxTree);
                var diagnostics = model.GetDeclarationDiagnostics(part.Span);
                var error = diagnostics.FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
                if (error != null)
                {
                    var hint = CompilerCheck.ReferenceHint(error, diagnostics);
                    return $"Fix the C# declaration first. {error}{hint}";
                }
            }
        }

        return string.Empty;
    }

    private static bool HasUnknownContract(List<INamedTypeSymbol> types, HashSet<ISymbol> family)
    {
        var owners = family.Select(member => member.ContainingType).ToHashSet(SymbolEqualityComparer.Default);
        foreach (var type in types)
        {
            if (type.BaseType?.TypeKind != TypeKind.Error && type.Interfaces.All(contract => contract.TypeKind != TypeKind.Error))
            {
                continue;
            }

            // A derived class can use an inherited method to implement another contract
            if (type.AllInterfaces.Any(contract => owners.Contains(contract.OriginalDefinition)))
            {
                return true;
            }

            for (var current = type; current != null; current = current.BaseType)
            {
                if (owners.Contains(current.OriginalDefinition))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
