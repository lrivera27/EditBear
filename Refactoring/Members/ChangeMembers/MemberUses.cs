using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class MemberUses(MemberRelations relations, CallArguments arguments)
{
    public Result<UsageChanges> Plan(MemberTarget target)
    {
        var changes = new UsageChanges();
        var names = relations.Names(target.Project, target.Member.Name, target.Destination);

        foreach (var name in names)
        {
            var model = target.Project.Model(name.SyntaxTree);

            if (target.Member is INamedTypeSymbol && IsAlias(name, model))
                continue;

            var symbol = Resolve(model, name, target.Member);

            if (symbol == null && UnrelatedGroup(model, name, target.Family))
                continue;

            if (symbol == null && name.Identifier.ValueText == target.Member.Name)
                return new Result<UsageChanges>.Failure($"unresolved use of {target.Member.Name}.");

            if (symbol == null)
                continue;

            // A rename may also redirect an existing use of the destination name
            if (target.Destination != null || symbol is IMethodSymbol)
                changes.Checks.Add(new BindingCheck { Name = name, Symbol = symbol });

            if (!target.Family.Contains(symbol))
                continue;

            if (target.Destination != null && InferredProjection(name))
                return new Result<UsageChanges>.Failure("Choose explicit names before renaming inferred projections.");

            if (target.Destination != null)
            {
                var rename = RefactoringEdit.Replace(name.SyntaxTree, name.Identifier.Span, target.Destination);
                changes.Edits.Add(rename);
            }

            var call = relations.Call(name);

            if (call == null && target.Options.Verb != "rename" && !InNameOf(name))
                return new Result<UsageChanges>.Failure("Unsupported method group.");

            if (call == null || target.Member is not IMethodSymbol selected || symbol is not IMethodSymbol bound)
            {
                changes.Other++;

                continue;
            }

            var planned = arguments.Plan(target.Options, selected, bound, call, model);

            if (planned is not Result<ArgumentChanges>.Success { Value: var result })
                return planned.PropagateFailure<UsageChanges>();

            changes.Edits.AddRange(result.Edits);
            changes.Replacements += result.Replacements;

            if (target.Options.Operation != null || target.Destination != null || result.Replacements > 0)
                changes.Calls++;
        }

        if (target.Options.Position != null && changes.Replacements == 0)
            return new Result<UsageChanges>.Failure("No call sites matched.");

        return new Result<UsageChanges>.Success(changes);
    }

    private bool IsAlias(SimpleNameSyntax name, SemanticModel model)
    {
        return name is IdentifierNameSyntax identifier &&
            (model.GetAliasInfo(identifier) != null || name.Parent is NameEqualsSyntax);
    }

    private ISymbol? Resolve(SemanticModel model, SimpleNameSyntax name, ISymbol selected)
    {
        var symbol = relations.Resolve(model, name);

        if (selected is INamedTypeSymbol && symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
            return constructor.ContainingType.OriginalDefinition;

        return symbol;
    }

    private bool UnrelatedGroup(SemanticModel model, SimpleNameSyntax name, HashSet<ISymbol> family)
    {
        var info = model.GetSymbolInfo(name);

        if (info.CandidateReason != CandidateReason.MemberGroup || info.CandidateSymbols.Length == 0)
            return false;

        return !info.CandidateSymbols.Any(s => family.Contains(s.OriginalDefinition));
    }

    private bool InferredProjection(SimpleNameSyntax name)
    {
        var parent = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access.Parent : name.Parent;

        return parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }

    private bool InNameOf(SimpleNameSyntax name)
    {
        return name
            .Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .Any(i => i.Expression.ToString() == "nameof");
    }
}
