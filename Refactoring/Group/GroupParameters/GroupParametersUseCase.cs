using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class GroupParametersUseCase(MemberRelations relations) : IUseCase<GroupParametersRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(GroupParametersRequest request)
    {
        // Replace the trailing parameter range with a single object
        var group = request.Group;
        var signature = RewriteSignature(group);

        // Redirect read-only references to the corresponding properties
        var body = RewriteBody(request.Project, group);

        if (body is not Result<List<RefactoringEdit>>.Success { Value: var edits })
            return body.PropagateFailure<RefactoringStepResult>();

        // Replace each bound call's trailing arguments with an object initializer
        var step = new RefactoringStepResult { Created = [group.File], Edits = [signature, .. edits] };
        var names = relations.Names(request.Project, group.Method.Name);
        var rewrittenCalls = 0;

        foreach (var name in names)
        {
            var model = request.Project.Model(name.SyntaxTree);
            var symbol = relations.Resolve(model, name);

            if (symbol == null)
                return new Result<RefactoringStepResult>.Failure("Unresolved method.");

            // A new parameter type can redirect calls to an existing overload
            if (symbol is IMethodSymbol)
                step.Checks.Add(new BindingCheck { Name = name, Symbol = symbol });

            if (!SymbolEqualityComparer.Default.Equals(symbol, group.Method))
                continue;

            var call = relations.Call(name);

            if (call == null)
                return new Result<RefactoringStepResult>.Failure("Unsupported method group.");

            var rewrite = RewriteCall(group, model, call);

            if (rewrite is not Result<List<RefactoringEdit>>.Success { Value: var callEdits })
                return rewrite.PropagateFailure<RefactoringStepResult>();

            step.Edits.AddRange(callEdits);
            rewrittenCalls++;
        }

        // Report changes only for invocations that were rewritten
        step.Summary.Add($"grouped parameters into {group.Type} and updated {rewrittenCalls} calls");

        return new Result<RefactoringStepResult>.Success(step);
    }

    private RefactoringEdit RewriteSignature(ParameterGroup group)
    {
        var parameters = group.Declaration.ParameterList.Parameters;
        var span = TextSpan.FromBounds(parameters[group.First].SpanStart, parameters.Last().Span.End);

        return RefactoringEdit.Replace(group.Declaration.SyntaxTree, span, $"{group.Type} {group.Name}");
    }

    private Result<List<RefactoringEdit>> RewriteBody(RefactoringProject project, ParameterGroup group)
    {
        var method = group.Declaration;
        var model = project.Model(method.SyntaxTree);
        var edits = new List<RefactoringEdit>();

        foreach (var name in method
            .DescendantNodes()
            .OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(name).Symbol is not IParameterSymbol parameter)
                continue;

            if (!SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, group.Method) || parameter.Ordinal < group.First)
                continue;

            var unsupportedUse = name.Parent is AssignmentExpressionSyntax or PostfixUnaryExpressionSyntax
                or PrefixUnaryExpressionSyntax or AnonymousObjectMemberDeclaratorSyntax;

            if (unsupportedUse || name
                .Ancestors()
                .OfType<InvocationExpressionSyntax>()
                .Any(i => i.Expression.ToString() == "nameof"))
                return new Result<List<RefactoringEdit>>.Failure("Choose read-only parameter uses.");

            var edit = RefactoringEdit.Replace(name, group.Name + "." + group.Properties[parameter.Ordinal - group.First]);
            edits.Add(edit);
        }

        return new Result<List<RefactoringEdit>>.Success(edits);
    }

    private Result<List<RefactoringEdit>> RewriteCall(
        ParameterGroup group,
        SemanticModel model,
        InvocationExpressionSyntax call)
    {
        var ns = group.Method.ContainingNamespace;
        var prefix = ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".";
        var create = $"new global::{prefix}{group.Type}";
        var edits = new List<RefactoringEdit>();
        var arguments = call.ArgumentList.Arguments;
        var label = "";

        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
                return new Result<List<RefactoringEdit>>.Failure("Unresolved argument.");

            var grouped = parameter.Ordinal >= group.First;

            if (!grouped && edits.Count != 0)
                return new Result<List<RefactoringEdit>>.Failure("Interleaved arguments are unsupported.");

            if (!grouped)
            {
                label = argument.NameColon == null ? label : group.Name + ": ";

                continue;
            }

            // Leave each expression in place so nested calls keep their binding checks
            var property = group.Properties[parameter.Ordinal - group.First];
            var initializer = edits.Count == 0 ? label + create + " { " : "";
            var span = TextSpan.FromBounds(argument.SpanStart, argument.Expression.SpanStart);
            var edit = RefactoringEdit.Replace(call.SyntaxTree, span, $"{initializer}{property} = ");
            edits.Add(edit);
        }

        if (edits.Count == 0)
        {
            var separator = arguments.Count == 0 ? "" : ", ";
            var addition = RefactoringEdit.Insert(call, call.ArgumentList.CloseParenToken.SpanStart, separator + label + create + "()");

            return new Result<List<RefactoringEdit>>.Success([addition]);
        }

        var closing = RefactoringEdit.Insert(call, arguments.Last().Span.End, " }");
        edits.Add(closing);

        return new Result<List<RefactoringEdit>>.Success(edits);
    }
}
