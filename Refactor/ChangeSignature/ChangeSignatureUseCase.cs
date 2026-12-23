using EditBear.EditSource;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactor;

internal class ChangeSignatureUseCase
{
    public SignaturePlan Execute(
        RefactorProject project,
        List<SymbolResolution> resolutions,
        ChangeSignatureRequest request,
        SourceChanges changes)
    {
        if (!request.HasPattern)
        {
            return PlanMethod(project, resolutions[0], request, changes);
        }

        if (request.ExpectedMembers is int expected && resolutions.Count != expected)
        {
            return new SignaturePlan { Error = $"Expected {expected} matches for '{request.Selector}' but found {resolutions.Count}." };
        }

        var contracts = resolutions.SelectMany(item => item.Interfaces).Distinct(StringComparer.Ordinal);
        var combined = new SignaturePlan { InterfaceName = string.Join(", ", contracts) };
        foreach (var resolution in resolutions)
        {
            // Each selected method has its own parameter order and required literal matches
            var plan = PlanMethod(project, resolution, request, changes);
            if (plan.Error.Length > 0)
            {
                combined.Error = $"Cannot change '{resolution.Target}'. {plan.Error}";
                return combined;
            }

            combined.Declarations += plan.Declarations;
            combined.Calls += plan.Calls;
            combined.Replacements += plan.Replacements;
        }

        return combined;
    }

    private static SignaturePlan PlanMethod(
        RefactorProject project,
        SymbolResolution resolution,
        ChangeSignatureRequest request,
        SourceChanges changes)
    {
        if (resolution.Target is not IMethodSymbol target || CSharpMethod.IsImplicitName(target.Name))
        {
            return new SignaturePlan { Error = "Choose a C# method without implicit uses." };
        }

        if (request.Operation == MethodEdit.ThreadParameter)
        {
            return ThreadParameter(project, resolution, request, changes);
        }

        if (request.Operation == MethodEdit.GroupParameters)
        {
            return GroupParameters(project, resolution, target, request, changes);
        }

        var plan = new SignaturePlan { InterfaceName = string.Join(", ", resolution.Interfaces) };
        plan.Error = Validate(request, target);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        if (request.Operation != MethodEdit.ReplaceArgument)
        {
            plan.Error = ChangeDeclarations(resolution, request, changes, plan);
        }

        if (plan.Error.Length > 0)
        {
            return plan;
        }

        plan.Error = ChangeCalls(resolution, request, changes, plan);
        return plan;
    }

    private static SignaturePlan GroupParameters(
        RefactorProject project,
        SymbolResolution resolution,
        IMethodSymbol target,
        ChangeSignatureRequest request,
        SourceChanges changes)
    {
        if (!ValidName(request.Parameter) || !ValidName(request.AddedParameterName))
        {
            return new SignaturePlan { Error = "Choose valid class and parameter names." };
        }

        if (SourceChange.ParseCount(request.GroupStart) is int position)
        {
            request.ArgumentIndex = position - 1;
        }
        else if (target.Parameters.FirstOrDefault(parameter => parameter.Name == request.GroupStart) is { } first)
        {
            request.ArgumentIndex = first.Ordinal;
        }
        else
        {
            var names = target.Parameters.Select(parameter => parameter.Name);
            return new SignaturePlan { Error = $"Choose the first grouped parameter by name or one-based position. Parameters in order: {string.Join(", ", names)}." };
        }

        var grouping = new ParameterObject(resolution, request, changes);
        return grouping.Plan(project, target);
    }

    private static SignaturePlan ThreadParameter(
        RefactorProject project,
        SymbolResolution resolution,
        ChangeSignatureRequest request,
        SourceChanges changes)
    {
        var name = request.AddedParameterName;
        if (!ValidName(name))
        {
            return new SignaturePlan { Error = "Choose a valid parameter name for --thread." };
        }

        var argument = ForwardedArgument.Find(resolution, request.Argument);
        if (argument == null)
        {
            return new SignaturePlan { Error = $"Select one exact literal, default or static argument in '{request.Selector}' with --from." };
        }

        var forwarding = new ThreadedParameter(project, argument, name, changes);
        return forwarding.Plan(resolution);
    }

    private static string ChangeDeclarations(
        SymbolResolution resolution,
        ChangeSignatureRequest request,
        SourceChanges changes,
        SignaturePlan plan)
    {
        foreach (var token in resolution.Declarations.Keys)
        {
            if (token.Parent is not MethodDeclarationSyntax method)
            {
                return "Unsupported method declaration.";
            }

            var model = resolution.Snapshot.GetSemanticModel(method.SyntaxTree);
            var error = SignatureEdits.ApplyToDeclaration(request, method, changes, model);
            if (error.Length > 0)
            {
                return error;
            }

            plan.Declarations++;
        }

        return string.Empty;
    }

    private static string ChangeCalls(
        SymbolResolution resolution,
        ChangeSignatureRequest request,
        SourceChanges changes,
        SignaturePlan plan)
    {
        foreach (var token in resolution.References)
        {
            var expression = SignatureEdits.ReferenceExpression(token);
            var model = resolution.Snapshot.GetSemanticModel(token.SyntaxTree!);
            if (expression?.Parent is not InvocationExpressionSyntax call || call.Expression != expression)
            {
                if (request.Operation is MethodEdit.ReplaceArgument or MethodEdit.RenameParameter
                    || expression?.Ancestors().OfType<InvocationExpressionSyntax>().Any(node => model.GetOperation(node) is INameOfOperation) == true)
                {
                    continue;
                }

                return "Review a method group before changing its signature.";
            }

            var error = SignatureEdits.ApplyToCall(request, model, call, changes, plan);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return request.Replacement != null && plan.Replacements == 0
            ? "No call sites matched the requested argument."
            : string.Empty;
    }

    private static string Validate(ChangeSignatureRequest request, IMethodSymbol target)
    {
        var parameters = target.Parameters;
        if (target.IsVararg || parameters.Any(parameter => parameter.IsParams))
        {
            return "Review variable argument lists before editing.";
        }

        if (request.Replacement is { } replacement)
        {
            if (replacement.Index < 0 || replacement.Index >= parameters.Length || replacement.OldValue == replacement.NewValue)
            {
                return "Choose a one-based argument and two distinct literals.";
            }

            var parameter = parameters[replacement.Index];
            var type = parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            if (!SignatureArgument.IsLiteral(type, replacement.OldValue) || !SignatureArgument.IsLiteral(type, replacement.NewValue))
            {
                return "Use two bool, int or string literals matching the parameter type.";
            }

            if (request.Operation == MethodEdit.RemoveParameter && request.Parameter == parameter.Name)
            {
                return "Cannot replace an argument of a removed parameter.";
            }
        }

        switch (request.Operation)
        {
            case MethodEdit.AddParameter:
                var parts = request.Parameter.Split(' ');
                if (parts.Length != 2 || !ValidName(parts[1]) || !SignatureArgument.IsLiteral(parts[0], request.Argument))
                {
                    return "Add a bool, int or string parameter and a matching C# literal.";
                }

                request.AddedParameterName = parts[1];
                break;
            case MethodEdit.ReplaceArgument:
                break;
            case MethodEdit.Reorder:
                var names = request.Parameter.Split(',', StringSplitOptions.TrimEntries).ToList();
                var original = parameters.Select(parameter => parameter.Name).ToList();
                if (target.IsExtensionMethod || !IsReordering(names, original))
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

    private static bool IsReordering(List<string> names, List<string> original)
    {
        if (names.Count != original.Count || names.SequenceEqual(original))
        {
            return false;
        }

        var sortedNames = names.Order();
        var sortedOriginal = original.Order();
        return sortedNames.SequenceEqual(sortedOriginal);
    }

    private static bool ValidName(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFactory.ParseToken(name).ValueText == name
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;
    }
}
