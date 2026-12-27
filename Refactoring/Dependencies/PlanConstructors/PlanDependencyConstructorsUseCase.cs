using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class PlanDependencyConstructorsUseCase : IUseCase<PlanDependencyConstructorsRequest, PlanDependencyConstructorsResult>
{
    private const string ParameterLine = """(?m)^([ \t]*)/// <param name="([^"]+)">[^\r\n]*?</param>[ \t]*\r?\n""";

    public Result<PlanDependencyConstructorsResult> Execute(PlanDependencyConstructorsRequest request)
    {
        // Apply the same parameter declaration to every selected class
        var dependency = request.Dependency;
        var parameter = $"{dependency.Type} {dependency.Name}";
        var edits = new List<RefactoringEdit>();

        // Finish every declaration before scanning callers
        foreach (var node in dependency.Targets.Values)
        {
            var planned = node.ParameterList is { } list
                ? Primary(node, list, parameter, dependency.Name)
                : Ordinary(request, node, parameter);

            if (planned is not Result<List<RefactoringEdit>>.Success { Value: var changes })
                return planned.PropagateFailure<PlanDependencyConstructorsResult>();

            edits.AddRange(changes);
        }

        // Keep the new signature beside its edits for call binding and reporting
        var result = new PlanDependencyConstructorsResult { Signature = dependency, Edits = edits };

        return new Result<PlanDependencyConstructorsResult>.Success(result);
    }

    private Result<List<RefactoringEdit>> Primary(
        ClassDeclarationSyntax node,
        ParameterListSyntax list,
        string parameter,
        string name)
    {
        if (node
            .DescendantTokens()
            .Any(token => token.ValueText == name))
            return new Result<List<RefactoringEdit>>.Failure("Primary constructor has a name conflict.");

        var insertion = list.InsertItem(list.Parameters, list.Parameters.Count, parameter);

        return new Result<List<RefactoringEdit>>.Success([insertion]);
    }

    private Result<List<RefactoringEdit>> Ordinary(
        PlanDependencyConstructorsRequest request,
        ClassDeclarationSyntax node,
        string parameter)
    {
        var dependency = request.Dependency;
        var field = "_" + dependency.Name;

        if (node
            .DescendantTokens()
            .Any(token => token.ValueText == field))
            return new Result<List<RefactoringEdit>>.Failure($"Conflict with {field}.");

        var constructor = node.Members
            .OfType<ConstructorDeclarationSyntax>()
            .FirstOrDefault(member => !member.Modifiers.Any(SyntaxKind.StaticKeyword));
        var fieldText = $"private readonly {dependency.Type} {field};";
        var assignment = $"{field} = {dependency.Name};";

        if (constructor == null)
            return NewConstructor(request, node, fieldText, parameter, assignment);

        var list = constructor.ParameterList;
        var position = request.Position ?? list.Parameters.Count;

        if (constructor.Body == null || constructor.Initializer != null)
            return new Result<List<RefactoringEdit>>.Failure("Unsupported constructor parameters.");

        if (position > list.Parameters.Count || constructor
            .DescendantTokens()
            .Any(token => token.ValueText == dependency.Name))
            return new Result<List<RefactoringEdit>>.Failure("Unsupported constructor parameters.");

        var newline = request.Project.Newline(node);
        var documentation = Documentation(request, constructor, position, newline);

        if (documentation is not Result<RefactoringEdit[]>.Success { Value: var comments })
            return documentation.PropagateFailure<List<RefactoringEdit>>();

        var indent = constructor.Indentation();
        var fieldLine = indent.Length == 0 ? fieldText + " " : indent + fieldText + newline;
        var declaration = RefactoringEdit.Insert(constructor, constructor.FullSpan.Start, fieldLine);
        var argument = list.InsertItem(list.Parameters, position, parameter);
        var brace = constructor.Body.OpenBraceToken;
        var spacing = brace.TrailingTrivia
            .ToFullString()
            .Contains('\n') ? newline + indent + "    " : " ";
        var initialization = RefactoringEdit.Insert(constructor, brace.Span.End, spacing + assignment);

        return new Result<List<RefactoringEdit>>.Success([declaration, .. comments, argument, initialization]);
    }

    private Result<List<RefactoringEdit>> NewConstructor(
        PlanDependencyConstructorsRequest request,
        ClassDeclarationSyntax node,
        string field,
        string parameter,
        string assignment)
    {
        if (request.Position > 0 || request.Documentation != null)
            return new Result<List<RefactoringEdit>>.Failure("Invalid parameter options.");

        var newline = request.Project.Newline(node);
        var text = $"{newline}    {field}{newline}{newline}    public {node.Identifier}({parameter}){newline}    {{{newline}        {assignment}{newline}    }}{newline}";
        var insertion = RefactoringEdit.Insert(node, node.OpenBraceToken.Span.End, text);

        return new Result<List<RefactoringEdit>>.Success([insertion]);
    }

    private Result<RefactoringEdit[]> Documentation(
        PlanDependencyConstructorsRequest request,
        ConstructorDeclarationSyntax constructor,
        int position,
        string newline)
    {
        var prefix = constructor
            .GetLeadingTrivia()
            .ToFullString();

        if (!prefix.Contains("<param") && request.Documentation == null)
            return new Result<RefactoringEdit[]>.Success([]);

        var matches = Regex.Matches(prefix, ParameterLine);
        var names = constructor.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText);
        var documented = matches.Select(match => match.Groups[2].Value);

        if (matches.Count == 0 || !names.SequenceEqual(documented) || Regex.Matches(prefix, "<param").Count != matches.Count)
            return new Result<RefactoringEdit[]>.Failure("Expected ordered parameter documentation.");

        var offset = position == matches.Count ? matches[^1].Index + matches[^1].Length : matches[position].Index;
        var escaped = SecurityElement.Escape(request.Documentation);
        var text = $"{matches[0].Groups[1].Value}/// <param name=\"{request.Dependency.Name}\">{escaped}</param>{newline}";
        var insertion = RefactoringEdit.Insert(constructor, constructor.FullSpan.Start + offset, text);

        return new Result<RefactoringEdit[]>.Success([insertion]);
    }
}
