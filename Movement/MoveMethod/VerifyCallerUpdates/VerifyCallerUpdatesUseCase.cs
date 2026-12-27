using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class VerifyCallerUpdatesUseCase : IUseCase<VerifyCallerUpdatesRequest, MovementPlan>
{
    public Result<MovementPlan> Execute(VerifyCallerUpdatesRequest request)
    {
        // Reject compiler errors anywhere in the rewritten project
        var updates = request.Updates;
        var diagnostics = updates.Compilation.FirstError();

        if (diagnostics != null)
            return new Result<MovementPlan>.Failure(diagnostics);

        // Resolve the original declaration in the unchanged compilation
        var method = request.Method;
        var original = method.DeclaringSyntaxReferences.Single();
        var previous = request.Original.GetSemanticModel(original.SyntaxTree);
        var declaration = original.GetSyntax();

        // Find the relocated declaration in the rewritten compilation
        var moved = FindMovedMethod(updates, method.Name);
        var current = updates.Compilation.GetSemanticModel(moved.SyntaxTree);

        // Compare the two sequences of bound names
        var before = Bindings(declaration, previous);
        var after = Bindings(moved, current);

        if (!before.SequenceEqual(after))
            return new Result<MovementPlan>.Failure("The moved method has different dependencies.");

        var target = current.GetDeclaredSymbol(moved);

        // Reject a successful compilation that redirected a call to a different method
        if (target == null || !CallsResolveToTarget(updates, target))
            return new Result<MovementPlan>.Failure("A rewritten call does not resolve to the moved method.");

        // Release the complete set of verified edits
        var plan = new MovementPlan { Changes = updates.Changes, MethodNames = [method.Name] };

        return new Result<MovementPlan>.Success(plan);
    }

    private MethodDeclarationSyntax FindMovedMethod(PlanCallerUpdatesResult updates, string methodName)
    {
        var changed = updates.Compilation.SyntaxTrees.Single(tree => tree.FilePath == updates.DestinationPath);

        return changed
            .GetRoot()
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(item =>
            {
                if (item.Identifier.ValueText != methodName)
                    return false;

                return item.Parent is ClassDeclarationSyntax type && type.Identifier.Text == updates.DestinationClass;
            });
    }

    private IEnumerable<string> Bindings(SyntaxNode method, SemanticModel model)
    {
        var names = method
            .DescendantNodes()
            .OfType<SimpleNameSyntax>();

        foreach (var name in names)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            yield return symbol?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? "";
        }
    }

    private bool CallsResolveToTarget(PlanCallerUpdatesResult updates, IMethodSymbol target)
    {
        foreach (var entry in updates.CallNamePositions)
        {
            var model = updates.Compilation.GetSemanticModel(entry.Key);
            var root = entry.Key.GetRoot();

            if (!entry.Value.All(position => MatchesCall(root, position, model, target)))
                return false;
        }

        return true;
    }

    private bool MatchesCall(SyntaxNode root, int position, SemanticModel model, IMethodSymbol target)
    {
        var token = root.FindToken(position);

        if (token.Parent is not SimpleNameSyntax name || name.SpanStart != position)
            return false;

        if (name.Parent is not MemberAccessExpressionSyntax access || access.Name != name)
            return false;

        if (access.Parent is not InvocationExpressionSyntax call || call.Expression != access)
            return false;

        var invoked = model.GetSymbolInfo(call).Symbol;

        return SymbolEqualityComparer.Default.Equals(invoked?.OriginalDefinition, target);
    }
}
