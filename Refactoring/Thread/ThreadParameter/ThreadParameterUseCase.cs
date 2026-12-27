using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ThreadParameterUseCase(MemberRelations relations) : IUseCase<ThreadParameterRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(ThreadParameterRequest request)
    {
        // Trace contracts and callers in breadth-first order up to each matching source
        var traced = TraceCallers(request);

        if (traced is not Result<ThreadGraph>.Success { Value: var graph })
            return traced.PropagateFailure<RefactoringStepResult>();

        // Reject any branch or cycle that cannot reach a matching source
        if (!AllReachSource(graph))
            return new Result<RefactoringStepResult>.Failure("No caller with a matching source parameter.");

        // Replace the placeholder and include every validated forwarding edit
        var step = Plan(request.Parameter, graph);

        return new Result<RefactoringStepResult>.Success(step);
    }

    private Result<ThreadGraph> TraceCallers(ThreadParameterRequest request)
    {
        var graph = new ThreadGraph();
        var pending = new Queue<IMethodSymbol>();
        pending.Enqueue(request.Parameter.Method);

        while (pending.TryDequeue(out var next))
        {
            if (graph.Edges.ContainsKey(next))
                continue;

            var family = relations.Family(request.Project, next);
            var declarations = AddParameters(request, family);

            if (declarations is not Result<List<RefactoringEdit>>.Success { Value: var edits })
                return declarations.PropagateFailure<ThreadGraph>();

            var references = FindCalls(request, family, next.Name);

            if (references is not Result<ThreadCallsResult>.Success { Value: var found })
                return references.PropagateFailure<ThreadGraph>();

            graph.Edits.AddRange(edits);
            graph.Checks.AddRange(found.Checks);
            graph.ForwardedCalls += found.Calls.Count;

            foreach (var member in family)
            {
                graph.Edges[member] = new HashSet<ISymbol>(family, SymbolEqualityComparer.Default);
            }

            foreach (var call in found.Calls)
            {
                graph.Edits.Add(call.Edit);

                if (call.Source == null)
                {
                    pending.Enqueue(call.Caller);
                    graph.Edges[call.Target].Add(call.Caller);

                    continue;
                }

                graph.SourceParameters.Add(call.Source);
                graph.Sources.Add(call.Target);
            }
        }

        return new Result<ThreadGraph>.Success(graph);
    }

    private Result<List<RefactoringEdit>> AddParameters(ThreadParameterRequest request, HashSet<ISymbol> family)
    {
        var edits = new List<RefactoringEdit>();
        var name = request.Parameter.Name;

        foreach (var symbol in family)
        {
            if (symbol is not IMethodSymbol method || method.IsExtensionMethod)
                return new Result<List<RefactoringEdit>>.Failure("Choose ordinary methods.");

            if (method.DeclaringSyntaxReferences is not [var reference] || reference.GetSyntax() is not MethodDeclarationSyntax declaration)
                return new Result<List<RefactoringEdit>>.Failure("Choose ordinary methods.");

            if (request.Project.PossibleVisualBasicUse(symbol.Name))
                return new Result<List<RefactoringEdit>>.Failure("Possible VB reference.");

            if (method.Parameters.Any(p => p.IsOptional || p.RefKind != RefKind.None || p.IsParams))
                return new Result<List<RefactoringEdit>>.Failure("Unsupported optional parameter.");

            if (declaration
                .DescendantTokens()
                .Any(t => t.ValueText == name && t.Parent?.Parent is not NameColonSyntax))
                return new Result<List<RefactoringEdit>>.Failure("Conflict with an existing identifier.");

            var model = request.Project.Model(declaration.SyntaxTree);
            var position = declaration.ParameterList.CloseParenToken.SpanStart;
            var type = request.Parameter.Type.ToMinimalDisplayString(model, position);
            var prefix = method.Parameters.Length == 0 ? "" : ", ";
            var edit = RefactoringEdit.Insert(declaration, position, $"{prefix}{type} {name}");
            edits.Add(edit);
        }

        return new Result<List<RefactoringEdit>>.Success(edits);
    }

    private Result<ThreadCallsResult> FindCalls(
        ThreadParameterRequest request,
        HashSet<ISymbol> family,
        string selected)
    {
        var found = new ThreadCallsResult();

        foreach (var name in relations.Names(request.Project, selected))
        {
            if (name
                .Ancestors()
                .OfType<InvocationExpressionSyntax>()
                .Any(i => i.Expression.ToString() == "nameof"))
                continue;

            var model = request.Project.Model(name.SyntaxTree);
            var member = relations.Resolve(model, name);

            if (member == null)
                return new Result<ThreadCallsResult>.Failure($"unresolved use of {selected}.");

            if (member is not IMethodSymbol target)
                continue;

            // The additional argument may capture an existing call to another overload
            found.Checks.Add(new BindingCheck { Name = name, Symbol = target });

            if (!family.Contains(target))
                continue;

            var call = relations.Call(name);

            if (call == null)
                return new Result<ThreadCallsResult>.Failure("Unsupported method group.");

            var caller = call.FirstAncestorOrSelf<MethodDeclarationSyntax>();

            if (caller == null || call.WithinCallback() || model.GetDeclaredSymbol(caller) is not IMethodSymbol method)
                return new Result<ThreadCallsResult>.Failure("Choose ordinary methods.");

            var supply = Supply(request.Parameter, method, call, target);

            if (supply is not Result<ForwardedCall>.Success { Value: var forwarded })
                return supply.PropagateFailure<ThreadCallsResult>();

            found.Calls.Add(forwarded);
        }

        return new Result<ThreadCallsResult>.Success(found);
    }

    private Result<ForwardedCall> Supply(
        ThreadParameter parameter,
        IMethodSymbol caller,
        InvocationExpressionSyntax call,
        IMethodSymbol target)
    {
        var name = parameter.Name;
        var candidates = caller.Parameters
            .Where(p => SymbolEqualityComparer.Default.Equals(p.Type, parameter.Type))
            .Where(p => parameter.Type.SpecialType == SpecialType.None || p.Name == name)
            .ToList();

        if (candidates.Count > 1 || candidates.Any(p => p.RefKind != RefKind.None))
            return new Result<ForwardedCall>.Failure("Choose one matching parameter.");

        var source = candidates.SingleOrDefault();
        var value = source == null ? name : SourceName(source);

        var list = call.ArgumentList;
        var prefix = list.Arguments.Count == 0 ? "" : ", ";
        var label = list.Arguments.Any(a => a.NameColon != null) ? name + ": " : "";
        var edit = RefactoringEdit.Insert(call, list.CloseParenToken.SpanStart, prefix + label + value);
        var forwarded = new ForwardedCall { Caller = caller, Target = target, Edit = edit, Source = source };

        return new Result<ForwardedCall>.Success(forwarded);
    }

    private string SourceName(IParameterSymbol source)
    {
        return SyntaxFacts.GetKeywordKind(source.Name) == SyntaxKind.None ? source.Name : "@" + source.Name;
    }

    private bool AllReachSource(ThreadGraph graph)
    {
        var reachable = new HashSet<ISymbol>(graph.Sources, SymbolEqualityComparer.Default);
        var count = -1;

        while (count != reachable.Count)
        {
            count = reachable.Count;

            foreach (var pair in graph.Edges.Where(pair => pair.Value.Overlaps(reachable)))
            {
                reachable.Add(pair.Key);
            }
        }

        return graph.Edges.Keys.All(reachable.Contains);
    }

    private RefactoringStepResult Plan(ThreadParameter parameter, ThreadGraph graph)
    {
        var replace = RefactoringEdit.Replace(parameter.Placeholder, parameter.Name);
        var calls = graph.ForwardedCalls;
        var sources = graph.SourceParameters.Select(source => $"Source: {source.ContainingSymbol}.{SourceName(source)}");
        var message = $"Planned declarations: {graph.Edges.Count}, call sites: {calls}";
        var summary = $"threaded {parameter.Name} into {parameter.Selector} and updated {calls} calls";

        return new RefactoringStepResult
        {
            Edits = [replace, .. graph.Edits],
            Checks = graph.Checks,
            Messages = [.. sources, message],
            Summary = [summary]
        };
    }
}
