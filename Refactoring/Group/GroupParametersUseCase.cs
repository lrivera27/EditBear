using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class GroupParametersUseCase(MemberRelations relations)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, MemberRequest request, List<BindingCheck> checks)
    {
        var words = request.Argument.Split(' ');
        if (request.Members is not [IMethodSymbol method] || method.ContainingType.TypeKind != TypeKind.Class ||
            method.IsVirtual || method.IsOverride || method.IsExtensionMethod || relations.Family(plan, method).Count != 1 ||
            method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not MethodDeclarationSyntax declaration ||
            words.Length != 2 || !plan.Identifier(words[0]) || !plan.Identifier(words[1]) || plan.PossibleVisualBasicUse(method.Name))
        {
            return new Result<RefactoringPlan>.Failure("Choose one ordinary method and a valid class and parameter name.");
        }

        var first = int.TryParse(request.Value, out var index) ? index - 1 : method.Parameters.FirstOrDefault(p => p.Name == request.Value)?.Ordinal ?? -1;
        if (first < 0 || first + 2 > method.Parameters.Length || method.Parameters.Any(p => p.RefKind != RefKind.None || p.IsParams) ||
            declaration.DescendantTokens().Any(t => t.ValueText == words[1]) || declaration.ParameterList.ToString().Contains('/'))
        {
            return new Result<RefactoringPlan>.Failure("Choose at least two simple parameters with no conflicts.");
        }

        var group = new ParameterGroup { Method = method, First = first, Name = words[1], Type = words[0] };
        var error = Generate(plan, declaration, group);
        if (error != null)
        {
            return new Result<RefactoringPlan>.Failure(error);
        }

        var usage = RewriteBody(plan, declaration, group);
        if (usage != null)
        {
            return new Result<RefactoringPlan>.Failure(usage);
        }

        foreach (var tree in plan.Compilation.SyntaxTrees)
        {
            var model = plan.Model(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where(n => n.Identifier.ValueText == method.Name))
            {
                var symbol = relations.Resolve(model, name);
                if (symbol == null)
                {
                    return new Result<RefactoringPlan>.Failure("Unresolved method.");
                }

                if (!SymbolEqualityComparer.Default.Equals(symbol, method))
                {
                    continue;
                }

                var call = relations.Call(name);
                if (call == null)
                {
                    return new Result<RefactoringPlan>.Failure("Unsupported method group.");
                }

                checks.Add(new BindingCheck { Name = name, Symbol = symbol });
                var failure = RewriteCall(plan, group, model, call);
                if (failure != null)
                {
                    return new Result<RefactoringPlan>.Failure(failure);
                }

                request.Calls++;
            }
        }

        plan.Summary.Add($"grouped parameters into {group.Type} and updated {request.Calls} calls");
        return new Result<RefactoringPlan>.Success(plan);
    }

    private string? Generate(RefactoringPlan plan, MethodDeclarationSyntax method, ParameterGroup group)
    {
        var parameters = method.ParameterList.Parameters;
        var ns = group.Method.ContainingNamespace;
        var accessibility = group.Method.ContainingType.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";
        var lines = new List<string>();
        if (!ns.IsGlobalNamespace)
        {
            lines.Add($"namespace {ns};");
        }

        lines.Add($"{accessibility} class {group.Type}");
        lines.Add("{");
        foreach (var parameter in parameters.Skip(group.First))
        {
            if (parameter.Type is not (PredefinedTypeSyntax or NullableTypeSyntax { ElementType: PredefinedTypeSyntax }) ||
                parameter.Default != null && parameter.Default.Value is not LiteralExpressionSyntax)
            {
                return "Only built-in types and literal defaults are supported.";
            }

            var name = parameter.Identifier.ValueText;
            var property = char.ToUpperInvariant(name[0]) + name[1..];
            var initializer = parameter.Default == null ? "" : $" = {parameter.Default.Value};";
            group.Properties.Add(property);
            lines.Add($"    public {parameter.Type} {property} {{ get; set; }}{initializer}");
        }

        lines.Add("}");
        var span = TextSpan.FromBounds(parameters[group.First].SpanStart, parameters.Last().Span.End);
        plan.Replace(method.SyntaxTree, span, $"{group.Type} {group.Name}");
        var directory = Path.GetDirectoryName(method.SyntaxTree.FilePath) ?? plan.Root;
        var destination = Path.Combine(directory, group.Type + ".cs");
        var newline = plan.Newline(method);
        var text = string.Join(newline, lines) + newline;
        return plan.Create(destination, text, method.SyntaxTree.FilePath);
    }

    private string? RewriteBody(RefactoringPlan plan, MethodDeclarationSyntax method, ParameterGroup group)
    {
        var model = plan.Model(method.SyntaxTree);
        foreach (var name in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(name).Symbol is not IParameterSymbol parameter ||
                !SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, group.Method) || parameter.Ordinal < group.First)
            {
                continue;
            }

            if (name.Parent is AssignmentExpressionSyntax or PostfixUnaryExpressionSyntax or PrefixUnaryExpressionSyntax or AnonymousObjectMemberDeclaratorSyntax ||
                name.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression.ToString() == "nameof"))
            {
                return "Choose read-only parameter uses.";
            }

            plan.Replace(name, group.Name + "." + group.Properties[parameter.Ordinal - group.First]);
        }

        return null;
    }

    private string? RewriteCall(RefactoringPlan plan, ParameterGroup group, SemanticModel model, InvocationExpressionSyntax call)
    {
        var arguments = call.ArgumentList.Arguments;
        var assignments = new List<string>();
        var label = "";
        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
            {
                return "Unresolved argument.";
            }

            if (parameter.Ordinal >= group.First)
            {
                var property = group.Properties[parameter.Ordinal - group.First];
                assignments.Add($"{property} = {argument.Expression}");
                continue;
            }

            if (assignments.Count != 0)
            {
                return "Interleaved arguments are unsupported.";
            }

            label = argument.NameColon == null ? label : group.Name + ": ";
        }

        var ns = group.Method.ContainingNamespace;
        var prefix = ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".";
        var initializer = assignments.Count == 0 ? "()" : " { " + string.Join(", ", assignments) + " }";
        var value = $"{label}new global::{prefix}{group.Type}{initializer}";
        if (assignments.Count == 0)
        {
            var separator = arguments.Count == 0 ? "" : ", ";
            plan.Insert(call, call.ArgumentList.CloseParenToken.SpanStart, separator + value);
            return null;
        }

        var span = TextSpan.FromBounds(arguments[^assignments.Count].SpanStart, arguments.Last().Span.End);
        plan.Replace(call.SyntaxTree, span, value);
        return null;
    }
}
