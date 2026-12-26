using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ThreadParameterUseCase(MemberRelations relations)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, MemberRequest request, List<BindingCheck> checks)
    {
        if (request.Members is not [IMethodSymbol method] || !plan.Identifier(request.Value) ||
            method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not MethodDeclarationSyntax declaration)
        {
            return new Result<RefactoringPlan>.Failure("Choose an ordinary method and valid identifier.");
        }

        var placeholders = declaration.DescendantNodes().OfType<ArgumentSyntax>().Where(a => a.Expression.ToString() == request.From).ToList();
        if (placeholders is not [var argument] || WithinCallback(argument))
        {
            return new Result<RefactoringPlan>.Failure("Choose one literal, default or static argument.");
        }

        var model = plan.Model(declaration.SyntaxTree);
        var symbol = model.GetSymbolInfo(argument.Expression).Symbol;
        if (argument.Expression is not (LiteralExpressionSyntax or DefaultExpressionSyntax) &&
            symbol is not (IFieldSymbol { IsStatic: true } or IPropertySymbol { IsStatic: true }))
        {
            return new Result<RefactoringPlan>.Failure("Unsupported placeholder.");
        }

        var type = model.GetTypeInfo(argument.Expression).ConvertedType;
        if (type is not INamedTypeSymbol { IsGenericType: false } named || named.TypeKind == TypeKind.Error)
        {
            return new Result<RefactoringPlan>.Failure("Unresolved placeholder type.");
        }

        plan.Replace(argument.Expression, request.Value);
        var work = new ThreadWork { Plan = plan, Request = request, Type = type, Checks = checks };
        work.Pending.Enqueue(method);
        while (work.Pending.TryDequeue(out var next))
        {
            if (work.Visited.Contains(next))
            {
                continue;
            }

            var family = relations.Family(plan, next);
            work.Visited.UnionWith(family);
            var failure = AddParameters(work, family);
            if (failure != null)
            {
                return new Result<RefactoringPlan>.Failure(failure);
            }

            var error = Forward(work, family, next);
            if (error != null)
            {
                return new Result<RefactoringPlan>.Failure(error);
            }
        }

        var reachable = new HashSet<ISymbol>(work.Sources, SymbolEqualityComparer.Default);
        var count = -1;
        while (count != reachable.Count)
        {
            count = reachable.Count;
            foreach (var pair in work.Edges.Where(pair => pair.Value.Overlaps(reachable)))
            {
                reachable.Add(pair.Key);
            }
        }

        if (work.Edges.Keys.Any(key => !reachable.Contains(key)))
        {
            return new Result<RefactoringPlan>.Failure("No caller with a matching source parameter.");
        }

        plan.Messages.Add($"Planned declarations: {request.Declarations}, call sites: {request.Calls}");
        plan.Summary.Add($"threaded {request.Value} into {request.Selector} and updated {request.Calls} calls");
        return new Result<RefactoringPlan>.Success(plan);
    }

    private bool WithinCallback(SyntaxNode node)
    {
        return node.Ancestors().Any(n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
    }

    private string? AddParameters(ThreadWork work, HashSet<ISymbol> family)
    {
        var name = work.Request.Value;
        var plan = work.Plan;
        foreach (var symbol in family)
        {
            if (symbol is not IMethodSymbol method || method.IsExtensionMethod || method.DeclaringSyntaxReferences.Length != 1 ||
                method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax declaration)
            {
                return "Choose ordinary methods.";
            }

            if (plan.PossibleVisualBasicUse(symbol.Name))
            {
                return "Possible VB reference.";
            }

            if (method.Parameters.Any(p => p.IsOptional || p.RefKind != RefKind.None || p.IsParams))
            {
                return "Unsupported optional parameter.";
            }

            if (declaration.DescendantTokens().Any(t => t.ValueText == name && t.Parent?.Parent is not NameColonSyntax))
            {
                return "Conflict with an existing identifier.";
            }

            var model = plan.Model(declaration.SyntaxTree);
            var position = declaration.ParameterList.CloseParenToken.SpanStart;
            var type = work.Type.ToMinimalDisplayString(model, position);
            var prefix = method.Parameters.Length == 0 ? "" : ", ";
            plan.Insert(declaration, position, $"{prefix}{type} {name}");
            work.Request.Declarations++;
            work.Edges[symbol] = new HashSet<ISymbol>(family, SymbolEqualityComparer.Default);
        }

        return null;
    }

    private string? Forward(ThreadWork work, HashSet<ISymbol> family, IMethodSymbol selected)
    {
        foreach (var tree in work.Plan.Compilation.SyntaxTrees)
        {
            var model = work.Plan.Compilation.GetSemanticModel(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where(n => n.Identifier.ValueText == selected.Name))
            {
                if (name.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression.ToString() == "nameof"))
                {
                    continue;
                }

                var member = relations.Resolve(model, name);
                if (member == null)
                {
                    return $"unresolved use of {selected.Name}.";
                }

                if (!family.Contains(member))
                {
                    continue;
                }

                var call = relations.Call(name);
                if (call == null)
                {
                    return "Unsupported method group.";
                }

                var caller = call.FirstAncestorOrSelf<MethodDeclarationSyntax>();
                if (caller == null || WithinCallback(call) || model.GetDeclaredSymbol(caller) is not IMethodSymbol method)
                {
                    return "Choose ordinary methods.";
                }

                work.Checks.Add(new BindingCheck { Name = name, Symbol = member });
                var error = Supply(work, method, member, call);
                if (error != null)
                {
                    return error;
                }
            }
        }

        return null;
    }

    private string? Supply(ThreadWork work, IMethodSymbol caller, ISymbol target, InvocationExpressionSyntax call)
    {
        var name = work.Request.Value;
        var candidates = caller.Parameters.Where(p => SymbolEqualityComparer.Default.Equals(p.Type, work.Type) &&
            (work.Type.SpecialType == SpecialType.None || p.Name == name)).ToList();
        if (candidates.Count > 1 || candidates.Any(p => p.RefKind != RefKind.None))
        {
            return "Choose one matching parameter.";
        }

        var value = name;
        if (candidates is [var source])
        {
            value = SyntaxFacts.GetKeywordKind(source.Name) == SyntaxKind.None ? source.Name : "@" + source.Name;
            work.Plan.Messages.Add($"Source: {caller}.{value}");
            work.Sources.Add(target);
        }
        else
        {
            work.Pending.Enqueue(caller);
            work.Edges[target].Add(caller);
        }

        var list = call.ArgumentList;
        var prefix = list.Arguments.Count == 0 ? "" : ", ";
        var label = list.Arguments.Any(a => a.NameColon != null) ? name + ": " : "";
        work.Plan.Insert(call, list.CloseParenToken.SpanStart, prefix + label + value);
        work.Request.Calls++;
        return null;
    }
}
