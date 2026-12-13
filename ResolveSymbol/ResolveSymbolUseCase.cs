using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.EditSource;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ResolveSymbol;

internal class ResolveSymbolUseCase
{
    private static readonly SymbolDisplayFormat QualifiedType = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    public SymbolLookup Execute(string selector, string path, List<string> references)
    {
        var load = RefactorProject.Load(path, references);
        return load.Project == null ? new SymbolLookup { Error = load.Error } : Execute(selector, load.Project);
    }

    public SymbolLookup Execute(string selector, RefactorProject project)
    {
        var request = new MethodSelector(selector);
        var missingOwner = request.Owner == string.Empty || request.Owner == null && request.HasSignature;
        if (missingOwner || !SyntaxFacts.IsValidIdentifier(request.Method))
        {
            return new SymbolLookup { Error = "Choose Type, Type.Member or Type.Method(types)." };
        }

        var compilation = project.Snapshot.Compilation;
        var types = compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>().ToList();
        var candidates = Candidates(types, request, selector);
        var matches = candidates;
        if (request.HasSignature)
        {
            matches = candidates.Where(member =>
            {
                var signature = Signature(member);
                return request.MatchesSignature(signature);
            }).ToList();
        }

        if (matches is not [var target])
        {
            return new SymbolLookup { Error = SelectionError(selector, candidates, matches) };
        }

        var result = new SymbolResolution(project.Snapshot, target) { Incomplete = project.Incomplete };
        var family = MemberFamily.Find(target, types);
        CollectDeclarations(result, family);
        result.Incomplete = CheckCoverage(result, types, family, project.VisualBasicFiles, request.Method);
        CollectReferences(result, family);
        return new SymbolLookup { Resolution = result };
    }

    private static string CheckCoverage(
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

    private static List<ISymbol> Candidates(List<INamedTypeSymbol> types, MethodSelector request, string selector)
    {
        var candidates = types
            .Where(type => type.Name == request.Owner || type.ToDisplayString(QualifiedType) == request.Owner)
            .SelectMany(type => type.GetMembers(request.Method))
            .Where(member => !member.IsImplicitlyDeclared && member is IMethodSymbol { MethodKind: MethodKind.Ordinary }
                or IPropertySymbol { IsIndexer: false } or IFieldSymbol)
            .ToList();
        if (!request.HasSignature)
        {
            var matchingTypes = types.Where(type => !type.IsImplicitlyDeclared
                && (type.Name == selector || type.ToDisplayString(QualifiedType) == selector));
            candidates.AddRange(matchingTypes);
        }

        return candidates;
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

    private static string DeclarationError(SymbolResolution resolution)
    {
        var owners = resolution.Declarations.Values.Select(member => member as INamedTypeSymbol ?? member.ContainingType)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var owner in owners)
        {
            foreach (var part in owner.DeclaringSyntaxReferences)
            {
                var model = resolution.Snapshot.GetSemanticModel(part.SyntaxTree);
                var error = model.GetDeclarationDiagnostics(part.Span).FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
                if (error != null)
                {
                    return $"Fix the C# declaration first. {error}";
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

    private static bool IsAttributeName(SimpleNameSyntax name)
    {
        var attribute = name.Ancestors().OfType<AttributeSyntax>().FirstOrDefault();
        return attribute?.Name.Span.End == name.Span.End;
    }

    private static void CollectReferences(SymbolResolution result, HashSet<ISymbol> family)
    {
        const string attributeSuffix = "Attribute";
        var shorthand = result.Target is INamedTypeSymbol && result.Target.Name.EndsWith(attributeSuffix, StringComparison.Ordinal)
            ? result.Target.Name[..^attributeSuffix.Length]
            : string.Empty;
        var files = result.Snapshot.Compilation.AnalyzeFiles(InspectFile);
        foreach (var file in files)
        {
            result.References.AddRange(file.Tokens);
            if (result.Incomplete.Length == 0)
            {
                result.Incomplete = file.Incomplete;
            }
        }

        FileReferences InspectFile(SyntaxTree tree)
        {
            var file = new FileReferences();
            var model = (SemanticModel?)null;
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                var attribute = name.Identifier.ValueText == shorthand && IsAttributeName(name);
                if (name.Identifier.ValueText != result.Target.Name && !attribute
                    || name.Parent is NameEqualsSyntax { Parent: UsingDirectiveSyntax or AnonymousObjectMemberDeclaratorSyntax })
                {
                    continue;
                }

                model ??= result.Snapshot.GetSemanticModel(tree);
                if (name is IdentifierNameSyntax identifier && model.GetAliasInfo(identifier) != null)
                {
                    continue;
                }

                var info = model.GetSymbolInfo(name);
                if (info.CandidateReason == CandidateReason.MemberGroup
                    && !info.CandidateSymbols.Select(MemberFamily.Definition).Any(family.Contains))
                {
                    continue;
                }

                var symbol = MemberFamily.BoundSymbol(info);
                if (symbol == null)
                {
                    if (file.Incomplete.Length == 0)
                    {
                        var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        file.Incomplete = $"Review unresolved '{result.Target.Name}' at {tree.FilePath}:{line}.";
                    }

                    continue;
                }

                var definition = MemberFamily.Definition(symbol);
                if (family.Contains(definition))
                {
                    file.Tokens.Add(name.Identifier);
                }
            }

            return file;
        }
    }
}
