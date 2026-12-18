using System.IO.Enumeration;
using EditBear.EditSource;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ResolveSymbol;

internal class SymbolResolver
{
    private static readonly SymbolDisplayFormat QualifiedType = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private readonly CompilationSnapshot _snapshot;
    private readonly string _incomplete;
    private readonly List<string> _visualBasicFiles;
    private readonly SymbolCoverage _coverage = new();
    private readonly List<INamedTypeSymbol> _types;
    private readonly Dictionary<string, List<INamedTypeSymbol>> _byName = new(StringComparer.Ordinal);

    public SymbolResolver(RefactorProject project)
    {
        _snapshot = project.Snapshot;
        _incomplete = project.Incomplete;
        _visualBasicFiles = project.VisualBasicFiles;
        var compilation = _snapshot.Compilation;
        _types = compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>().ToList();
        foreach (var type in _types)
        {
            Index(type.Name, type);
            var qualified = type.ToDisplayString(QualifiedType);
            if (type.Name != qualified)
            {
                Index(qualified, type);
            }
        }
    }

    private void Index(string name, INamedTypeSymbol type)
    {
        if (!_byName.TryGetValue(name, out var types))
        {
            types = [];
            _byName.Add(name, types);
        }

        types.Add(type);
    }

    public SymbolLookup Resolve(string selector)
    {
        var request = new MethodSelector(selector);
        var lookup = Select(request);
        if (lookup.Resolution is { } target)
        {
            CollectReferences([target]);
        }

        return lookup;
    }

    public void CollectReferences(List<SymbolResolution> targets, bool includeNameOf = true)
    {
        SymbolCoverage.CheckVisualBasic(targets, _visualBasicFiles);
        SymbolReferences.Collect(targets, includeNameOf);
    }

    public SymbolLookup Select(MethodSelector request)
    {
        var selector = request.Text;
        var missingOwner = request.Owner == string.Empty || request.Owner == null && request.HasSignature;
        if (missingOwner || !SyntaxFacts.IsValidIdentifier(request.Method))
        {
            return new SymbolLookup { Error = "Choose Type, Type.Member or Type.Method(types)." };
        }

        var candidates = Candidates(request);
        var matches = MatchSignature(candidates, request);
        if (matches is not [var target])
        {
            return new SymbolLookup { Error = SelectionError(selector, candidates, matches) };
        }

        var resolution = ResolveMember(target);
        return new SymbolLookup { Matches = [resolution] };
    }

    public SymbolLookup SelectMembers(MethodSelector pattern)
    {
        if (pattern.Owner == null || !_byName.TryGetValue(pattern.Owner, out var owners) || owners is not [var owner])
        {
            return new SymbolLookup { Error = $"Choose one C# type for '{pattern.Text}'. Include its namespace if needed." };
        }

        var members = owner.GetMembers()
            .Where(SupportsSelection)
            .Where(member => FileSystemName.MatchesSimpleExpression(pattern.Method, member.Name, ignoreCase: false))
            .GroupBy(member => member.Name, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal);
        var resolutions = new List<SymbolResolution>();
        foreach (var group in members)
        {
            var candidates = group.ToList();
            var matches = MatchSignature(candidates, pattern);
            if (matches.Count == 0)
            {
                continue;
            }

            if (matches is not [var target])
            {
                var selector = $"{pattern.Owner}.{group.Key}";
                var error = SelectionError(selector, candidates, matches);
                return new SymbolLookup { Error = error };
            }

            var resolution = ResolveMember(target);
            resolutions.Add(resolution);
        }

        if (resolutions.Count == 0)
        {
            return new SymbolLookup { Error = $"No C# members matched '{pattern.Text}'." };
        }

        return new SymbolLookup { Matches = resolutions };
    }

    private static bool SupportsSelection(ISymbol member)
    {
        return !member.IsImplicitlyDeclared && member is IMethodSymbol { MethodKind: MethodKind.Ordinary }
            or IPropertySymbol { IsIndexer: false } or IFieldSymbol;
    }

    internal SymbolResolution ResolveMember(ISymbol target)
    {
        var result = new SymbolResolution(_snapshot, target) { Incomplete = _incomplete };
        result.Family = MemberFamily.Find(target, _types);
        CollectDeclarations(result, result.Family);
        result.Incomplete = _coverage.CheckDeclaration(result, _types);
        return result;
    }

    private List<ISymbol> Candidates(MethodSelector request)
    {
        var owners = request.Owner != null ? _byName.GetValueOrDefault(request.Owner) : null;
        var candidates = (owners ?? [])
            .SelectMany(type => type.GetMembers(request.Method))
            .Where(SupportsSelection)
            .ToList();
        if (!request.HasSignature && _byName.TryGetValue(request.Text, out var types))
        {
            var matchingTypes = types.Where(type => !type.IsImplicitlyDeclared);
            candidates.AddRange(matchingTypes);
        }

        return candidates;
    }

    private static List<ISymbol> MatchSignature(List<ISymbol> candidates, MethodSelector request)
    {
        if (!request.HasSignature)
        {
            return candidates;
        }

        return candidates.Where(member =>
        {
            var signature = Signature(member);
            return request.MatchesSignature(signature);
        }).ToList();
    }

    private static string SelectionError(string selector, List<ISymbol> candidates, List<ISymbol> matches)
    {
        var reason = matches.Count == 0 ? "Could not find" : "Ambiguous";
        var suggestions = (matches.Count > 0 ? matches : candidates)
            .Select(member => member is INamedTypeSymbol type
                ? type.ToDisplayString(QualifiedType)
                : $"{member.ContainingType.ToDisplayString(QualifiedType)}.{member.Name}{Signature(member)}")
            .Order(StringComparer.Ordinal);
        return $"{reason} C# member '{selector}'." + MethodSelector.Suggestions(suggestions);
    }

    private static string Signature(ISymbol member)
    {
        return member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is MethodDeclarationSyntax method
            ? CSharpMethod.Signature(method)
            : string.Empty;
    }

    private static void CollectDeclarations(SymbolResolution result, HashSet<ISymbol> family)
    {
        foreach (var member in family)
        {
            if (member is INamedTypeSymbol type)
            {
                AddDeclaration(result, type);
                foreach (var constructor in type.GetMembers().OfType<IMethodSymbol>().Where(HasTypeIdentifier))
                {
                    AddDeclaration(result, constructor);
                }

                continue;
            }

            if (member.ContainingType.TypeKind == TypeKind.Interface)
            {
                result.Interfaces.Add(member.ContainingType.Name);
            }

            if (member.IsImplicitlyDeclared || member.DeclaringSyntaxReferences.Length == 0)
            {
                result.RenameRestriction = $"Review external or implicit contract '{member}'.";
                continue;
            }

            AddDeclaration(result, member);
            var implementation = member switch
            {
                IMethodSymbol method => (ISymbol?)method.PartialImplementationPart,
                IPropertySymbol property => property.PartialImplementationPart,
                _ => null,
            };
            if (implementation != null)
            {
                AddDeclaration(result, implementation);
            }
        }
    }

    private static bool HasTypeIdentifier(IMethodSymbol method)
    {
        if (method.IsImplicitlyDeclared || method.MethodKind is not (MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor))
        {
            return false;
        }

        // Primary constructors share the identifier already selected for the type
        return method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is ConstructorDeclarationSyntax or DestructorDeclarationSyntax;
    }

    private static void AddDeclaration(SymbolResolution result, ISymbol member)
    {
        foreach (var declaration in member.DeclaringSyntaxReferences)
        {
            var identifier = declaration.GetSyntax() switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier,
                ConstructorDeclarationSyntax constructor => constructor.Identifier,
                DestructorDeclarationSyntax destructor => destructor.Identifier,
                MethodDeclarationSyntax method => method.Identifier,
                PropertyDeclarationSyntax property => property.Identifier,
                VariableDeclaratorSyntax field => field.Identifier,
                _ => default,
            };
            if (identifier.ValueText != result.Target.Name)
            {
                result.RenameRestriction = $"Unsupported declaration for '{member}'.";
                continue;
            }

            var definition = MemberFamily.Definition(member);
            result.Declarations.Add(identifier, definition);
        }
    }
}
