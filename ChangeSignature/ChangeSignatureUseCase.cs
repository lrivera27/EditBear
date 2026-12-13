using EditBear.EditSource;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureUseCase
{
    public SignaturePlan Execute(
        RefactorProject project,
        SymbolResolution resolution,
        ChangeSignatureRequest request)
    {
        if (resolution.Target is not IMethodSymbol target || CSharpMethod.IsImplicitName(target.Name))
        {
            return new SignaturePlan { Error = "Choose a C# method without implicit uses." };
        }

        var plan = new SignaturePlan { InterfaceName = string.Join(", ", resolution.Interfaces) };
        plan.Error = Validate(request, target);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        var changes = new SourceChanges();
        var models = resolution.Declarations.Keys.Concat(resolution.References.Keys)
            .Select(token => token.SyntaxTree!).Distinct().ToDictionary(tree => tree, tree => resolution.Compilation.GetSemanticModel(tree));
        foreach (var token in resolution.Declarations.Keys)
        {
            if (request.Operation == MethodEdit.ReplaceArgument)
            {
                break;
            }

            if (token.Parent is not MethodDeclarationSyntax method)
            {
                return new SignaturePlan { Error = "Unsupported method declaration." };
            }

            plan.Error = ChangeDeclaration(request, method, changes, models[token.SyntaxTree!]);
            if (plan.Error.Length > 0)
            {
                return plan;
            }

            plan.Declarations++;
        }

        foreach (var token in resolution.References.Keys)
        {
            var expression = token.Parent?.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax
                ? token.Parent.Parent
                : token.Parent;
            var model = models[token.SyntaxTree!];
            if (expression?.Parent is not InvocationExpressionSyntax call || call.Expression != expression)
            {
                if (request.Operation is MethodEdit.ReplaceArgument or MethodEdit.RenameParameter
                    || expression?.Ancestors().OfType<InvocationExpressionSyntax>().Any(node => model.GetOperation(node) is INameOfOperation) == true)
                {
                    continue;
                }

                return new SignaturePlan { Error = "Review a method group before changing its signature." };
            }

            plan.Error = ChangeCall(request, model, call, changes, out var changed);
            if (plan.Error.Length > 0)
            {
                return plan;
            }

            if (changed)
            {
                plan.Calls++;
            }
        }

        if (request.Operation == MethodEdit.ReplaceArgument && plan.Calls == 0)
        {
            return new SignaturePlan { Error = "No call sites matched the requested argument." };
        }

        plan.Error = project.Change(changes);
        if (plan.Error.Length == 0)
        {
            plan.Error = BindingCheck.Verify(resolution.Compilation, project, changes, [target.Name]);
        }

        return plan;
    }

    private static string Validate(ChangeSignatureRequest request, IMethodSymbol target)
    {
        var parameters = target.Parameters;
        if (target.IsVararg || parameters.Any(parameter => parameter.IsParams))
        {
            return "Review variable argument lists before editing.";
        }

        switch (request.Operation)
        {
            case MethodEdit.AddParameter:
                var parts = request.Parameter.Split(' ');
                if (parts.Length != 2 || !ValidName(parts[1]) || !SignatureArgument.IsLiteral(parts[0], request.Argument))
                {
                    return "Add a bool, int or string parameter and a matching C# literal.";
                }

                break;
            case MethodEdit.ReplaceArgument:
                if (request.ArgumentIndex < 0 || request.ArgumentIndex >= parameters.Length || request.OldArgument == request.Argument)
                {
                    return "Choose a one-based argument and two distinct literals.";
                }

                var type = parameters[request.ArgumentIndex].Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                if (!SignatureArgument.IsLiteral(type, request.OldArgument) || !SignatureArgument.IsLiteral(type, request.Argument))
                {
                    return "Use two bool, int or string literals matching the parameter type.";
                }

                break;
            case MethodEdit.Reorder:
                var names = request.Parameter.Split(',', StringSplitOptions.TrimEntries).ToList();
                var original = parameters.Select(parameter => parameter.Name).ToList();
                if (target.IsExtensionMethod || names.Count != original.Count || names.SequenceEqual(original)
                    || !names.Order().SequenceEqual(original.Order()))
                {
                    return "Provide each parameter once in a different order on a non-extension method.";
                }

                request.Order = names.Select(name => original.IndexOf(name)).ToList();
                break;
            default:
                var selected = parameters.FirstOrDefault(parameter => parameter.Name == request.Parameter);
                if (selected == null || target.IsExtensionMethod && selected.Ordinal == 0
                    || request.Operation == MethodEdit.RenameParameter && !ValidName(request.Argument))
                {
                    return "Choose an existing parameter and valid names.";
                }

                request.ArgumentIndex = selected.Ordinal;
                break;
        }

        return string.Empty;
    }

    private static bool ValidName(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFactory.ParseToken(name).ValueText == name
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;
    }

    private static string ChangeDeclaration(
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
            for (var index = 0; index < parameters.Count; index++)
            {
                var original = parameters[index];
                var wanted = parameters[request.Order[index]];
                if (original != wanted)
                {
                    changes.Add(method.SyntaxTree, original.Span, wanted.ToString());
                }
            }

            return string.Empty;
        }

        var adding = request.Operation == MethodEdit.AddParameter;
        var newName = adding ? request.Parameter.Split(' ')[1] : request.Argument;
        if (newName.Length > 0 && method.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == newName))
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
            if (use.Identifier.ValueText != symbol.Name || use.Parent is NameColonSyntax
                || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, symbol))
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

    private static string ChangeCall(
        ChangeSignatureRequest request,
        SemanticModel model,
        InvocationExpressionSyntax call,
        SourceChanges changes,
        out bool changed)
    {
        changed = false;
        var list = call.ArgumentList;
        var arguments = list.Arguments;
        if (request.Operation == MethodEdit.AddParameter)
        {
            var name = request.Parameter.Split(' ')[1];
            var value = arguments.Any(item => item.NameColon != null) ? $"{name}: {request.Argument}" : request.Argument;
            Append(changes, list.CloseParenToken, arguments.Count, value);
            changed = true;
            return string.Empty;
        }

        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter } supplied)
            {
                return $"Cannot resolve argument at '{call.SyntaxTree.FilePath}'.";
            }

            if (request.Operation == MethodEdit.Reorder)
            {
                // Name existing arguments in place to preserve evaluation order and comments
                if (argument.NameColon == null)
                {
                    var name = SyntaxFacts.GetKeywordKind(parameter.Name) == SyntaxKind.None ? parameter.Name : "@" + parameter.Name;
                    changes.Insert(call.SyntaxTree, argument.SpanStart, name + ": ");
                    changed = true;
                }

                continue;
            }

            if (parameter.Ordinal != request.ArgumentIndex)
            {
                continue;
            }

            switch (request.Operation)
            {
                case MethodEdit.ReplaceArgument:
                    if (argument.Expression is LiteralExpressionSyntax literal && literal.Token.Text == request.OldArgument)
                    {
                        changes.Replace(literal.Token, request.Argument);
                        changed = true;
                    }

                    break;
                case MethodEdit.RemoveParameter:
                    if (argument.RefKindKeyword.RawKind != 0 || supplied.InConversion.IsUserDefined
                        || argument.Expression is not LiteralExpressionSyntax
                        && model.GetSymbolInfo(argument.Expression).Symbol is not (ILocalSymbol or IParameterSymbol))
                    {
                        return "Remove only arguments with no side effects, such as literals or simple locals.";
                    }

                    Remove(changes, arguments, index);
                    changed = true;
                    break;
                case MethodEdit.RenameParameter:
                    if (argument.NameColon != null)
                    {
                        changes.Replace(argument.NameColon.Name.Identifier, request.Argument);
                        changed = true;
                    }

                    break;
            }

            break;
        }

        return string.Empty;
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

        changes.Add(current.SyntaxTree, TextSpan.FromBounds(start, end), string.Empty);
    }
}
