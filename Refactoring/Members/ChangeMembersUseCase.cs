using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactoring;

public class ChangeMembersUseCase(MemberRelations relations)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, MemberRequest request, List<BindingCheck> checks)
    {
        foreach (var member in request.Members)
        {
            var family = relations.Family(plan, member);
            var destination = Destination(request, member.Name);
            var error = Validate(plan, request, member, family, destination);
            if (error != null)
            {
                return new Result<RefactoringPlan>.Failure($"{member}: {error}");
            }

            var count = request.Replacements;
            var declarationError = Declarations(plan, request, member, family, destination);
            if (declarationError != null)
            {
                return new Result<RefactoringPlan>.Failure($"{member}: {declarationError}");
            }

            var usageError = Uses(plan, request, member, family, destination, checks);
            if (usageError != null)
            {
                return new Result<RefactoringPlan>.Failure($"{member}: {usageError}");
            }

            if (request.Position >= 0 && count == request.Replacements)
            {
                return new Result<RefactoringPlan>.Failure($"{member}: No call sites matched.");
            }
        }

        Report(plan, request);
        return new Result<RefactoringPlan>.Success(plan);
    }

    private string? Destination(MemberRequest request, string name)
    {
        var index = request.Pattern.IndexOf('*');
        if (index < 0)
        {
            return request.Rename;
        }

        var length = name.Length - request.Pattern.Length + 1;
        var capture = name.Substring(index, length);
        return request.Rename?.Replace("*", capture);
    }

    private string? Validate(
        RefactoringPlan plan,
        MemberRequest request,
        ISymbol member,
        HashSet<ISymbol> family,
        string? destination)
    {
        if (plan.PossibleVisualBasicUse(member.Name))
        {
            return "A possible VB reference requires review.";
        }

        var unsafeDeclaration = plan.Compilation.GetDeclarationDiagnostics().FirstOrDefault(d =>
            d.Severity == DiagnosticSeverity.Error && d.Id is "CS0101" or "CS0260" or "CS0263" or "CS0262");
        if (unsafeDeclaration != null)
        {
            return unsafeDeclaration.ToString();
        }

        if (plan.Types().Any(type => type.BaseType?.TypeKind == TypeKind.Error || type.Interfaces.Any(i => i.TypeKind == TypeKind.Error)))
        {
            return "An unresolved base class or interface prevents contract discovery.";
        }

        if (family.Any(s => s.DeclaringSyntaxReferences.Length == 0 || s.Name != member.Name && !s.Name.EndsWith("." + member.Name, StringComparison.Ordinal)))
        {
            return "Unsupported external contract.";
        }

        if (member.Name is "GetEnumerator" or "Equals" or "Dispose" or "GetAwaiter" or "MoveNext")
        {
            return "Implicit method use requires review.";
        }

        if (destination != null && (!plan.Identifier(destination) || destination is "Dispose" or "GetEnumerator" || destination.StartsWith("get_") || destination.StartsWith("set_")))
        {
            return "Choose a valid new identifier.";
        }

        if (destination != null && family.Any(s => s.ContainingType?.Name == destination || s.ContainingType?.GetMembers(destination).Any() == true || s.Name == destination))
        {
            return "Conflict with an existing identifier.";
        }

        if (member is not IMethodSymbol method)
        {
            return null;
        }

        if (request.Verb != "rename" && family.OfType<IMethodSymbol>().Any(m => m.IsVararg || m.IsExtensionMethod || m.Parameters.Any(p => p.IsOptional || p.IsParams || p.RefKind != RefKind.None)))
        {
            return "Unsupported optional or indirect parameter.";
        }

        if (request.Position >= method.Parameters.Length)
        {
            return "Choose a one-based argument position.";
        }

        if (request.Position >= 0 && !Replacement(request, method.Parameters[request.Position]))
        {
            return "Choose distinct literals matching the parameter type.";
        }

        if (request.Operation == "--add")
        {
            var parts = request.Value.Split(' ');
            return parts.Length == 2 && plan.Identifier(parts[1]) && Literal(parts[0], request.Argument)
                ? null : "Expected a parameter and matching literal.";
        }

        if (request.Operation == "--reorder")
        {
            var names = request.Value.Split(',').Order();
            return names.SequenceEqual(method.Parameters.Select(p => p.Name).Order()) ? null : "Supply all parameter names.";
        }

        if (request.Operation is not ("--remove" or "--rename"))
        {
            return null;
        }

        var parameter = method.Parameters.FirstOrDefault(p => p.Name == request.Value);
        if (parameter == null || request.Operation == "--rename" && !plan.Identifier(request.Argument))
        {
            return "Invalid parameter.";
        }

        return request.Operation == "--remove" && parameter.Ordinal == request.Position ? "Cannot replace removed parameter." : null;
    }

    private bool Replacement(MemberRequest request, IParameterSymbol parameter)
    {
        var type = parameter.Type.ToDisplayString();
        return request.From != request.To && Literal(type, request.From) && Literal(type, request.To);
    }

    private bool Literal(string type, string text)
    {
        var expression = SyntaxFactory.ParseExpression(text);
        if (expression.ContainsDiagnostics || expression.ToString() != text)
        {
            return false;
        }

        return expression is LiteralExpressionSyntax literal && literal.Token.Value switch
        {
            int => type == "int",
            string => type == "string",
            bool => type == "bool",
            _ => false
        };
    }

    private string? Declarations(
        RefactoringPlan plan,
        MemberRequest request,
        ISymbol member,
        HashSet<ISymbol> family,
        string? destination)
    {
        foreach (var symbol in family)
        {
            if (symbol.ContainingType?.TypeKind == TypeKind.Interface)
            {
                plan.Messages.Add($"Scope includes {symbol.ContainingType.Name} callers.");
            }

            if (request.Operation == null && destination == null)
            {
                continue;
            }

            var declarations = symbol.DeclaringSyntaxReferences.ToList();
            if (symbol is IMethodSymbol { PartialImplementationPart: { } other })
            {
                declarations.AddRange(other.DeclaringSyntaxReferences);
            }

            if (symbol is IPropertySymbol { PartialImplementationPart: { } property })
            {
                declarations.AddRange(property.DeclaringSyntaxReferences);
            }

            foreach (var reference in declarations)
            {
                var node = reference.GetSyntax();
                var identifier = node switch
                {
                    MethodDeclarationSyntax m => m.Identifier,
                    BaseTypeDeclarationSyntax t => t.Identifier,
                    PropertyDeclarationSyntax p => p.Identifier,
                    VariableDeclaratorSyntax v => v.Identifier,
                    _ => default
                };
                if (identifier == default)
                {
                    return "Unsupported declaration.";
                }

                request.Declarations++;
                if (destination != null)
                {
                    plan.Replace(node.SyntaxTree, identifier.Span, destination);
                }

                if (node is TypeDeclarationSyntax type && destination != null)
                {
                    request.Declarations += type.Members.Count(m => m is ConstructorDeclarationSyntax or DestructorDeclarationSyntax);
                    RenameConstructors(plan, type, destination);
                }

                if (node is not MethodDeclarationSyntax method || member is not IMethodSymbol selected || request.Operation == null)
                {
                    continue;
                }

                var error = Parameters(plan, request, selected, method);
                if (error != null)
                {
                    return error;
                }
            }
        }

        return null;
    }

    private void RenameConstructors(RefactoringPlan plan, TypeDeclarationSyntax type, string destination)
    {
        foreach (var constructor in type.Members.OfType<ConstructorDeclarationSyntax>())
        {
            plan.Replace(type.SyntaxTree, constructor.Identifier.Span, destination);
        }

        foreach (var destructor in type.Members.OfType<DestructorDeclarationSyntax>())
        {
            plan.Replace(type.SyntaxTree, destructor.Identifier.Span, destination);
        }
    }

    private string? Parameters(RefactoringPlan plan, MemberRequest request, IMethodSymbol selected, MethodDeclarationSyntax method)
    {
        var parameters = method.ParameterList.Parameters;
        var newName = request.Operation switch
        {
            "--add" => request.Value.Split(' ')[1],
            "--rename" => request.Argument,
            _ => null
        };
        if (newName != null && method.DescendantTokens().Any(t => t.ValueText == newName))
        {
            return "Conflict with existing identifier.";
        }

        if (request.Operation == "--add")
        {
            var prefix = parameters.Count > 0 ? ", " : "";
            plan.Insert(method, method.ParameterList.CloseParenToken.SpanStart, prefix + request.Value);
            return null;
        }

        if (request.Operation == "--reorder")
        {
            if (parameters.Count == 0 || method.ParameterList.DescendantTrivia().Any(t => t.IsKind(SyntaxKind.MultiLineCommentTrivia) || t.IsKind(SyntaxKind.SingleLineCommentTrivia)))
            {
                return "Choose a nonempty parameter list without embedded comments.";
            }

            var reordered = request.Value.Split(',').Select(name => parameters[selected.Parameters.Single(p => p.Name == name).Ordinal]);
            var span = TextSpan.FromBounds(parameters.First().SpanStart, parameters.Last().Span.End);
            plan.Replace(method.SyntaxTree, span, string.Join(", ", reordered));
            return null;
        }

        var ordinal = selected.Parameters.Single(p => p.Name == request.Value).Ordinal;
        var model = plan.Model(method.SyntaxTree);
        var target = model.GetDeclaredSymbol(parameters[ordinal]);
        foreach (var name in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            if (name.Parent is NameColonSyntax || symbol is not IParameterSymbol || !SymbolEqualityComparer.Default.Equals(symbol, target))
            {
                continue;
            }

            if (request.Operation == "--remove")
            {
                return "Cannot remove a used parameter.";
            }

            plan.Replace(name, request.Argument);
        }

        if (request.Operation == "--remove")
        {
            Remove(plan, parameters, ordinal);
            return null;
        }

        plan.Replace(method.SyntaxTree, parameters[ordinal].Identifier.Span, request.Argument);
        return null;
    }

    private void Remove<T>(RefactoringPlan plan, SeparatedSyntaxList<T> list, int index) where T : SyntaxNode
    {
        var start = index == 0 ? list[0].SpanStart : list[index - 1].Span.End;
        var end = index == 0 && list.Count > 1 ? list[1].SpanStart : list[index].Span.End;
        var span = TextSpan.FromBounds(start, end);
        plan.Replace(list[index].SyntaxTree, span, "");
    }

    private string? Uses(
        RefactoringPlan plan,
        MemberRequest request,
        ISymbol member,
        HashSet<ISymbol> family,
        string? destination,
        List<BindingCheck> checks)
    {
        foreach (var tree in plan.Compilation.SyntaxTrees)
        {
            var model = plan.Model(tree);
            var names = tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>();
            foreach (var name in names.Where(n => n.Identifier.ValueText == member.Name || n.Identifier.ValueText == destination))
            {
                if (member is INamedTypeSymbol && name is IdentifierNameSyntax identifier &&
                    (model.GetAliasInfo(identifier) != null || name.Parent is NameEqualsSyntax))
                {
                    continue;
                }

                var symbol = relations.Resolve(model, name);
                if (symbol == null && UnrelatedGroup(model, name, family))
                {
                    continue;
                }
                if (symbol == null && name.Identifier.ValueText == member.Name)
                {
                    return $"unresolved use of {member.Name}.";
                }

                if (symbol == null)
                {
                    continue;
                }

                if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor && member is INamedTypeSymbol)
                {
                    symbol = constructor.ContainingType.OriginalDefinition;
                }

                if (destination != null || symbol is IMethodSymbol)
                {
                    checks.Add(new BindingCheck { Name = name, Symbol = symbol });
                }

                if (!family.Contains(symbol))
                {
                    continue;
                }

                if (destination != null)
                {
                    var expression = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? (SyntaxNode)access : name;
                    if (expression.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null } or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax })
                    {
                        return "Choose explicit names before renaming inferred projections.";
                    }

                    plan.Replace(tree, name.Identifier.Span, destination);
                }

                var call = relations.Call(name);
                if (call == null || member is not IMethodSymbol selected || symbol is not IMethodSymbol bound)
                {
                    var referenceError = Reference(name, request);
                    if (referenceError != null)
                    {
                        return referenceError;
                    }

                    continue;
                }

                var error = Arguments(plan, request, selected, bound, call, model);
                if (error != null)
                {
                    return error;
                }
            }
        }

        return null;
    }

    private bool UnrelatedGroup(SemanticModel model, SimpleNameSyntax name, HashSet<ISymbol> family)
    {
        var info = model.GetSymbolInfo(name);
        return info.CandidateReason == CandidateReason.MemberGroup && info.CandidateSymbols.Length > 0 &&
            !info.CandidateSymbols.Any(s => family.Contains(s.OriginalDefinition));
    }

    private string? Reference(SimpleNameSyntax name, MemberRequest request)
    {
        var nameOf = name.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression.ToString() == "nameof");
        if (!nameOf && request.Verb != "rename")
        {
            return "Unsupported method group.";
        }

        request.Other++;
        return null;
    }

    private string? Arguments(
        RefactoringPlan plan,
        MemberRequest request,
        IMethodSymbol selected,
        IMethodSymbol bound,
        InvocationExpressionSyntax call,
        SemanticModel model)
    {
        if (request.Verb == "rename")
        {
            request.Calls++;
            return null;
        }

        var arguments = call.ArgumentList.Arguments;
        var replacements = request.Replacements;
        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
            {
                return "unresolved argument.";
            }

            var ordinal = parameter.Ordinal;
            var original = selected.Parameters[ordinal].Name;
            if (request.Operation == "--remove" && original == request.Value)
            {
                var symbol = model.GetSymbolInfo(argument.Expression).Symbol;
                var conversion = model.GetConversion(argument.Expression);
                if (conversion.IsUserDefined || argument.Expression is not LiteralExpressionSyntax && symbol is not (ILocalSymbol or IParameterSymbol))
                {
                    return "Cannot remove an argument with possible side effects.";
                }

                var index = arguments.IndexOf(argument);
                Remove(plan, arguments, index);
                continue;
            }

            if (request.Operation == "--rename" && original == request.Value && argument.NameColon != null)
            {
                plan.Replace(argument.NameColon.Name, request.Argument);
            }

            if (request.Operation == "--reorder" && argument.NameColon == null)
            {
                plan.Insert(argument, argument.SpanStart, bound.Parameters[ordinal].Name + ": ");
            }

            if (ordinal == request.Position && argument.Expression.ToString() == request.From && argument.Expression is LiteralExpressionSyntax)
            {
                plan.Replace(argument.Expression, request.To);
                request.Replacements++;
            }
        }

        if (request.Operation == "--add")
        {
            var prefix = arguments.Count == 0 ? "" : ", ";
            var label = arguments.Any(a => a.NameColon != null) ? request.Value.Split(' ')[1] + ": " : "";
            plan.Insert(call, call.ArgumentList.CloseParenToken.SpanStart, prefix + label + request.Argument);
        }

        if (request.Operation != null || request.Rename != null || request.Replacements > replacements)
        {
            request.Calls++;
        }

        return null;
    }

    private void Report(RefactoringPlan plan, MemberRequest request)
    {
        var calls = request.Calls;
        var count = request.Members.Count;
        var selector = count > 1 ? $"{count} methods matching '{request.Selector}'" : request.Selector;
        if (request.Verb == "rename" && count == 1 && request.Members[0] is IMethodSymbol method)
        {
            selector = method.ToDisplayString();
        }

        var callCount = calls == 1 ? "1 call" : $"{calls} calls";
        var details = request.Declarations > 1 ? $"{request.Declarations} declarations, {callCount}" : callCount;
        if (request.Other > 0)
        {
            details += $", {request.Other} other use" + (request.Other > 1 ? "s" : "");
        }

        var replaced = request.Replacements > 0 ? $", replaced arguments: {request.Replacements}" : "";
        var other = request.Other > 0 ? $", other uses: {request.Other}" : "";
        plan.Messages.Add($"Planned declarations: {request.Declarations}, call sites: {calls}{other}{replaced}.");
        var action = request.Operation switch
        {
            "--add" => "added parameter " + request.Value.Split(' ')[1],
            "--remove" => "removed parameter " + request.Value,
            "--rename" => "renamed parameter " + request.Value + " to " + request.Argument,
            "--reorder" => "reordered parameters",
            _ => ""
        };
        var target = count > 1 ? selector : selector.Split('(')[0];
        var summary = $"updated {callCount} to {target}";
        if (request.Rename != null)
        {
            var source = count > 1 ? $"{count} members" : selector;
            summary = $"renamed {source} to {request.Rename} ({details})";
        }

        if (action.Length > 0)
        {
            summary = request.Operation == "--add" && request.Rename == null
                ? $"added a parameter to {target} and updated {callCount}"
                : summary + " and " + action;
        }

        if (request.Replacements > 0 && request.Rename != null)
        {
            summary += $" and replaced {request.Replacements} arguments";
        }

        if (request.Replacements > 0 && request.Verb == "change-signature" && request.Rename == null)
        {
            summary += $", {request.Replacements} literal replacements";
        }

        plan.Summary.Add(summary);
    }
}
