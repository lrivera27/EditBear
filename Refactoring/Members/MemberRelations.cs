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

    public ISymbol? Resolve(SemanticModel model, SimpleNameSyntax name)
    {
        var info = model.GetSymbolInfo(name);
        var symbol = info.Symbol;
        if (symbol == null && info.CandidateReason == CandidateReason.MemberGroup && info.CandidateSymbols.Length == 1)
        {
            symbol = info.CandidateSymbols[0];
        }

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

    public HashSet<ISymbol> Family(RefactoringPlan plan, ISymbol member)
    {
        var family = new HashSet<ISymbol>(SymbolEqualityComparer.Default) { member };
        if (member is INamedTypeSymbol or IFieldSymbol)
        {
            return family;
        }

        var types = plan.Types().ToList();
        var size = 0;
        while (size < family.Count)
        {
            size = family.Count;
            foreach (var type in types)
            {
                foreach (var candidate in type.GetMembers(member.Name))
                {
                    var parent = candidate switch
                    {
                        IMethodSymbol m => (ISymbol?)m.OverriddenMethod,
                        IPropertySymbol p => p.OverriddenProperty,
                        _ => null
                    };
                    Link(family, candidate, parent);
                }

                foreach (var contract in type.AllInterfaces.SelectMany(i => i.GetMembers(member.Name)))
                {
                    var implementation = type.FindImplementationForInterfaceMember(contract);
                    Link(family, contract, implementation);
                }
            }
        }

        return family;
    }

    private void Link(HashSet<ISymbol> family, ISymbol left, ISymbol? right)
    {
        if (right == null)
        {
            return;
        }

        if (family.Contains(left.OriginalDefinition) || family.Contains(right.OriginalDefinition))
        {
            family.Add(left.OriginalDefinition);
            family.Add(right.OriginalDefinition);
        }
    }
}
