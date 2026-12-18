using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal class SymbolCoverage
{
    private readonly Dictionary<INamedTypeSymbol, string> _declarationErrors = new(SymbolEqualityComparer.Default);
    private List<INamedTypeSymbol>? _unknownContracts;

    public string CheckDeclaration(SymbolResolution result, List<INamedTypeSymbol> types)
    {
        var target = result.Target;
        var incomplete = result.Incomplete;

        if (target is IMethodSymbol or IPropertySymbol && HasUnknownContract(types, result.Family))
        {
            incomplete = $"Review unresolved base types related to '{target}'.";
        }

        if (incomplete.Length == 0)
        {
            incomplete = DeclarationError(result);
        }

        return incomplete;
    }

    public static void CheckVisualBasic(List<SymbolResolution> targets, List<string> files)
    {
        // Search in file order without keeping every VB source in memory. After a hit, only
        // an earlier selector can take priority over that diagnostic
        var limit = targets.Count;
        foreach (var file in files)
        {
            if (limit == 0)
            {
                return;
            }

            var source = SourceFiles.Read(file);
            for (var index = 0; index < limit; index++)
            {
                var target = targets[index];
                if (!VisualBasicSource.MayReferenceMethod(source, target.Target.Name))
                {
                    continue;
                }

                target.Incomplete = $"Review possible VB reference in '{file}'. Semantic edits require C# callers.";
                limit = index;
                break;
            }
        }
    }

    private string DeclarationError(SymbolResolution resolution)
    {
        var owners = resolution.Declarations.Values.Select(member => member as INamedTypeSymbol ?? member.ContainingType)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var owner in owners)
        {
            if (!_declarationErrors.TryGetValue(owner, out var error))
            {
                error = CheckOwner(resolution.Snapshot, owner);
                _declarationErrors.Add(owner, error);
            }

            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private static string CheckOwner(CompilationSnapshot snapshot, INamedTypeSymbol owner)
    {
        foreach (var part in owner.DeclaringSyntaxReferences)
        {
            var model = snapshot.GetSemanticModel(part.SyntaxTree);
            var diagnostics = model.GetDeclarationDiagnostics(part.Span);
            var error = diagnostics.FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
            if (error != null)
            {
                var hint = CompilerCheck.ReferenceHint(error, diagnostics);
                return $"Fix the C# declaration first. {error}{hint}";
            }
        }

        return string.Empty;
    }

    private bool HasUnknownContract(List<INamedTypeSymbol> types, HashSet<ISymbol> family)
    {
        _unknownContracts ??= types.Where(type => type.BaseType?.TypeKind == TypeKind.Error
            || type.Interfaces.Any(contract => contract.TypeKind == TypeKind.Error)).ToList();
        if (_unknownContracts.Count == 0)
        {
            return false;
        }

        var owners = family.Select(member => member.ContainingType).ToHashSet(SymbolEqualityComparer.Default);
        foreach (var type in _unknownContracts)
        {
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
