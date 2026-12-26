using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactoring;

public class CallArguments
{
    public Result<ArgumentChanges> Plan(
        MemberArguments options,
        IMethodSymbol selected,
        IMethodSymbol bound,
        InvocationExpressionSyntax call,
        SemanticModel model)
    {
        var changes = new ArgumentChanges();

        if (options.Verb == "rename")
            return new Result<ArgumentChanges>.Success(changes);

        var arguments = call.ArgumentList.Arguments;

        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
                return new Result<ArgumentChanges>.Failure("unresolved argument.");

            var ordinal = parameter.Ordinal;
            var original = selected.Parameters[ordinal].Name;

            var removeArgument = options.Operation == "--remove" && original == options.Value;

            if (removeArgument && !SafeToRemove(argument, model))
                return new Result<ArgumentChanges>.Failure("Cannot remove an argument with possible side effects.");

            if (removeArgument)
            {
                var index = arguments.IndexOf(argument);
                var remove = arguments.RemoveItem(index);
                changes.Edits.Add(remove);

                continue;
            }

            if (options.Operation == "--rename" && original == options.Value && argument.NameColon != null)
            {
                var rename = RefactoringEdit.Replace(argument.NameColon.Name, options.Argument);
                changes.Edits.Add(rename);
            }

            if (options.Operation == "--reorder" && argument.NameColon == null)
            {
                var label = RefactoringEdit.Insert(argument, argument.SpanStart, bound.Parameters[ordinal].Name + ": ");
                changes.Edits.Add(label);
            }

            if (ordinal == options.Position && MatchesLiteral(argument, options.From))
            {
                var replacement = RefactoringEdit.Replace(argument.Expression, options.To);
                changes.Edits.Add(replacement);
                changes.Replacements++;
            }
        }

        if (options.Operation == "--add")
        {
            var added = AddArgument(call, options);
            changes.Edits.Add(added);
        }

        return new Result<ArgumentChanges>.Success(changes);
    }

    private bool SafeToRemove(ArgumentSyntax argument, SemanticModel model)
    {
        var symbol = model.GetSymbolInfo(argument.Expression).Symbol;
        var conversion = model.GetConversion(argument.Expression);

        if (conversion.IsUserDefined)
            return false;

        return argument.Expression is LiteralExpressionSyntax || symbol is ILocalSymbol or IParameterSymbol;
    }

    private bool MatchesLiteral(ArgumentSyntax argument, string from)
    {
        return argument.Expression.ToString() == from && argument.Expression is LiteralExpressionSyntax;
    }

    private RefactoringEdit AddArgument(InvocationExpressionSyntax call, MemberArguments options)
    {
        var arguments = call.ArgumentList.Arguments;
        var prefix = arguments.Count == 0 ? "" : ", ";
        var label = arguments.Any(a => a.NameColon != null) ? options.Value.Split(' ')[1] + ": " : "";

        return RefactoringEdit.Insert(call, call.ArgumentList.CloseParenToken.SpanStart, prefix + label + options.Argument);
    }
}
