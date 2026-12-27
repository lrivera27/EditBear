using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class MemberRelations
{
    public ISymbol? Normalize(ISymbol? symbol)
    {
        return symbol switch
        {
            IMethodSymbol m => (m.PartialDefinitionPart ?? m.ReducedFrom ?? m).OriginalDefinition,
            _ => symbol?.OriginalDefinition
        };
    }

    public IEnumerable<SimpleNameSyntax> Names(RefactoringProject project, string source, string? destination = null)
    {
        var names = Names(project);

        return names.Where(name => name.Identifier.ValueText == source || name.Identifier.ValueText == destination);
    }

    public IEnumerable<SimpleNameSyntax> Names(RefactoringProject project)
    {
        return project.Compilation.SyntaxTrees.SelectMany(tree => tree
            .GetRoot()
            .DescendantNodes()
            .OfType<SimpleNameSyntax>());
    }

    public ISymbol? Resolve(SemanticModel model, SimpleNameSyntax name)
    {
        var info = model.GetSymbolInfo(name);
        var symbol = info.Symbol;

        if (symbol == null && info.CandidateReason == CandidateReason.MemberGroup && info.CandidateSymbols.Length == 1)
            symbol = info.CandidateSymbols[0];

        return Normalize(symbol);
    }

    public InvocationExpressionSyntax? Call(SimpleNameSyntax name)
    {
        SyntaxNode expression = name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access,
            MemberBindingExpressionSyntax binding => binding,
            _ => name
        };

        return expression.Parent is InvocationExpressionSyntax call && call.Expression == expression ? call : null;
    }

    public HashSet<ISymbol> Family(RefactoringProject project, ISymbol member)
    {
        var family = new HashSet<ISymbol>(SymbolEqualityComparer.Default) { member };

        if (member is INamedTypeSymbol or IFieldSymbol)
            return family;

        var links = project
            .Types()
            .SelectMany(type => Relations(type, member.Name))
            .ToList();
        var size = 0;

        while (size < family.Count)
        {
            size = family.Count;

            // Visit edges in declaration order so discoveries can extend the same pass
            foreach (var link in links)
            {
                if (!family.Contains(link.Declaration) && !family.Contains(link.Related))
                    continue;

                family.Add(link.Declaration);
                family.Add(link.Related);
            }
        }

        return family;
    }

    private IEnumerable<MemberRelation> Relations(INamedTypeSymbol type, string name)
    {
        foreach (var candidate in type.GetMembers(name))
        {
            ISymbol? parent = candidate switch
            {
                IMethodSymbol method => method.OverriddenMethod,
                IPropertySymbol property => property.OverriddenProperty,
                _ => null
            };

            if (parent != null)
                yield return new MemberRelation { Declaration = candidate.OriginalDefinition, Related = parent.OriginalDefinition };
        }

        foreach (var contract in type.AllInterfaces.SelectMany(i => i.GetMembers(name)))
        {
            var implementation = type.FindImplementationForInterfaceMember(contract);

            if (implementation != null)
                yield return new MemberRelation { Declaration = contract.OriginalDefinition, Related = implementation.OriginalDefinition };
        }
    }
}
