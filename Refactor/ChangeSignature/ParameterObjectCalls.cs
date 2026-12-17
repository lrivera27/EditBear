using EditBear.EditSource;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class ParameterObjectCalls(
    ChangeSignatureRequest request,
    Dictionary<int, string> properties,
    SourceChanges changes)
{
    public string Apply(SymbolResolution resolution, SignaturePlan plan)
    {
        var scope = resolution.Target.ContainingNamespace;
        var type = scope.IsGlobalNamespace ? "global::" + request.Parameter : $"global::{scope}.{request.Parameter}";
        foreach (var token in resolution.References)
        {
            var expression = token.Parent?.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax
                ? token.Parent.Parent
                : token.Parent;
            if (expression?.Parent is not InvocationExpressionSyntax call || call.Expression != expression)
            {
                return "Review method groups before grouping parameters.";
            }

            var model = resolution.Snapshot.GetSemanticModel(call.SyntaxTree);
            var error = WrapArguments(call, model, type);
            if (error.Length > 0)
            {
                return error;
            }

            plan.Calls++;
        }

        return string.Empty;
    }

    private string WrapArguments(InvocationExpressionSyntax call, SemanticModel model, string type)
    {
        var arguments = call.ArgumentList.Arguments;
        var tree = call.SyntaxTree;
        var started = false;
        var named = false;

        // Keep expressions in place, including side effects, comments and out-of-order named arguments
        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
            {
                return $"Cannot resolve argument at '{tree.FilePath}'.";
            }

            if (!properties.TryGetValue(parameter.Ordinal, out var property))
            {
                if (started)
                {
                    return "Keep all grouped arguments together at the end to preserve evaluation order.";
                }

                named |= argument.NameColon != null;
                continue;
            }

            var prefix = string.Empty;
            if (!started)
            {
                var name = named ? request.AddedParameterName + ": " : string.Empty;
                prefix = $"{name}new {type} {{ ";
                started = true;
            }

            if (argument.NameColon != null && argument.NameColon.DescendantTrivia().Any(SourceComments.IsComment))
            {
                return "Review comments inside a named argument before grouping it.";
            }

            var span = TextSpan.FromBounds(argument.SpanStart, argument.Expression.SpanStart);
            changes.Add(tree, span, $"{prefix}{property} = ");
        }

        if (started)
        {
            changes.Insert(tree, arguments[^1].Span.End, " }");
            return string.Empty;
        }

        var separator = arguments.Count == 0 ? string.Empty : ", ";
        var label = named ? request.AddedParameterName + ": " : string.Empty;
        changes.Insert(tree, call.ArgumentList.CloseParenToken.SpanStart, $"{separator}{label}new {type}()");
        return string.Empty;
    }
}
