using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal static class SignatureEdits
{
    public static string ApplyToDeclaration(
        ChangeSignatureRequest request,
        MethodDeclarationSyntax method,
        SourceChanges changes,
        SemanticModel model)
    {
        var list = method.ParameterList;
        var parameters = list.Parameters;
        if (method.Modifiers.Any(SyntaxKind.ExternKeyword) || parameters.Any(item => item.Default != null || item.Modifiers.Any(SyntaxKind.ParamsKeyword)))
        {
            return "Use a source method without optional or params parameters.";
        }

        if (request.Operation == MethodEdit.Reorder)
        {
            ReorderParameters(method, request.Order, changes);

            return string.Empty;
        }

        var adding = request.Operation == MethodEdit.AddParameter;
        var newName = adding ? request.AddedParameterName : request.Argument;
        if (newName.Length > 0 && method.DescendantTokens().Any(token =>
        {
            // A named argument labels another method's parameter
            return token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == newName
                && token.Parent?.Parent is not NameColonSyntax { Parent: ArgumentSyntax };
        }))
        {
            return $"Review existing parameter or identifier '{newName}'.";
        }

        if (adding)
        {
            Append(changes, list.CloseParenToken, parameters.Count, request.Parameter);
            return string.Empty;
        }

        var parameter = parameters[request.ArgumentIndex];
        var symbol = model.GetDeclaredSymbol(parameter);
        if (symbol == null || parameter.AttributeLists.Count > 0 || parameter.Modifiers.Any(SyntaxKind.OutKeyword))
        {
            return "Review attributed or output parameters before changing the signature.";
        }

        var remove = request.Operation == MethodEdit.RemoveParameter;
        foreach (var use in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (use.Identifier.ValueText != symbol.Name || use.Parent is NameColonSyntax)
            {
                continue;
            }

            var referencedSymbol = model.GetSymbolInfo(use).Symbol;
            if (!SymbolEqualityComparer.Default.Equals(referencedSymbol, symbol))
            {
                continue;
            }

            if (remove || use.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
                or ArgumentSyntax { Parent: TupleExpressionSyntax, NameColon: null })
            {
                return $"Review use of '{symbol.Name}' before editing this parameter.";
            }

            changes.Replace(use.Identifier, newName);
        }

        if (remove)
        {
            Remove(changes, parameters, request.ArgumentIndex);
        }
        else
        {
            changes.Replace(parameter.Identifier, newName);
        }

        return string.Empty;
    }

    public static string ApplyToCall(
        ChangeSignatureRequest request,
        SemanticModel model,
        InvocationExpressionSyntax call,
        SourceChanges changes,
        SignaturePlan plan)
    {
        var changed = false;
        var list = call.ArgumentList;
        var arguments = list.Arguments;
        if (request.Operation == MethodEdit.AddParameter)
        {
            AppendArgument(changes, call, request.AddedParameterName, request.Argument);
            if (request.Replacement == null)
            {
                plan.Calls++;
                return string.Empty;
            }

            changed = true;
        }

        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            var matched = argument.Expression is LiteralExpressionSyntax literal && literal.Token.Text == request.Replacement?.OldValue
                ? literal
                : null;
            if (matched == null && request.Operation is MethodEdit.AddParameter or MethodEdit.ReplaceArgument)
            {
                continue;
            }

            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter } supplied)
            {
                return $"Cannot resolve argument at '{call.SyntaxTree.FilePath}'.";
            }

            // Name existing arguments in place to preserve evaluation order and comments
            if (request.Operation == MethodEdit.Reorder && argument.NameColon == null)
            {
                var name = SyntaxFacts.GetKeywordKind(parameter.Name) == SyntaxKind.None ? parameter.Name : "@" + parameter.Name;
                changes.Insert(call.SyntaxTree, argument.SpanStart, name + ": ");
                changed = true;
            }

            if (matched != null && request.Replacement is { } replacement && parameter.Ordinal == replacement.Index)
            {
                changes.Replace(matched.Token, replacement.NewValue);
                plan.Replacements++;
                changed = true;
            }

            if (parameter.Ordinal != request.ArgumentIndex)
            {
                continue;
            }

            if (request.Operation == MethodEdit.RenameParameter && argument.NameColon != null)
            {
                changes.Replace(argument.NameColon.Name.Identifier, request.Argument);
                changed = true;
            }

            if (request.Operation != MethodEdit.RemoveParameter)
            {
                continue;
            }

            if (!CanRemoveArgument(argument, supplied, model))
            {
                return "Remove only arguments with no side effects, such as literals or simple locals.";
            }

            Remove(changes, arguments, index);
            changed = true;
        }

        if (changed)
        {
            plan.Calls++;
        }

        return string.Empty;
    }

    internal static SyntaxNode? ReferenceExpression(SyntaxToken token)
    {
        return token.Parent?.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax
            ? token.Parent.Parent
            : token.Parent;
    }

    internal static void AppendArgument(
        SourceChanges changes,
        InvocationExpressionSyntax call,
        string name,
        string argument)
    {
        var list = call.ArgumentList;
        var arguments = list.Arguments;
        var value = arguments.Any(item => item.NameColon != null) ? $"{name}: {argument}" : argument;
        Append(changes, list.CloseParenToken, arguments.Count, value);
    }

    private static void ReorderParameters(MethodDeclarationSyntax method, List<int> order, SourceChanges changes)
    {
        var parameters = method.ParameterList.Parameters;
        for (var index = 0; index < parameters.Count; index++)
        {
            var original = parameters[index];
            var wanted = parameters[order[index]];
            if (original == wanted)
            {
                continue;
            }

            var parameterText = wanted.ToString();
            changes.Add(method.SyntaxTree, original.Span, parameterText);
        }
    }

    private static bool CanRemoveArgument(ArgumentSyntax argument, IArgumentOperation supplied, SemanticModel model)
    {
        if (argument.RefKindKeyword.RawKind != 0 || supplied.InConversion.IsUserDefined)
        {
            return false;
        }

        return argument.Expression is LiteralExpressionSyntax
            || model.GetSymbolInfo(argument.Expression).Symbol is ILocalSymbol or IParameterSymbol;
    }

    private static void Append(SourceChanges changes, SyntaxToken close, int count, string value)
    {
        var position = close.GetPreviousToken().Span.End;
        changes.Insert(close.SyntaxTree!, position, count == 0 ? value : ", " + value);
    }

    private static void Remove<T>(SourceChanges changes, SeparatedSyntaxList<T> items, int index) where T : SyntaxNode
    {
        var current = items[index];
        var start = current.SpanStart;
        var end = current.Span.End;
        if (index > 0)
        {
            start = items.GetSeparator(index - 1).SpanStart;
        }
        else if (items.Count > 1)
        {
            end = items.GetSeparator(0).Span.End;
            if (items[1].GetLeadingTrivia().Count == 0 && items.GetSeparator(0).TrailingTrivia.All(t => t.IsKind(SyntaxKind.WhitespaceTrivia)))
            {
                end = items[1].SpanStart;
            }
        }

        var removedSpan = TextSpan.FromBounds(start, end);
        changes.Add(current.SyntaxTree, removedSpan, string.Empty);
    }
}
