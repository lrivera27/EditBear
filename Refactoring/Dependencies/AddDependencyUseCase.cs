using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class AddDependencyUseCase(DependencyContext context, TestUsage usage)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, DependencyRequest request)
    {
        foreach (var node in request.Targets.Values)
        {
            var error = Declare(plan, request, node);
            if (error != null)
            {
                return new Result<RefactoringPlan>.Failure(error);
            }
        }

        foreach (var tree in plan.Compilation.SyntaxTrees)
        {
            var model = plan.Model(tree);
            foreach (var creation in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var type = model.GetTypeInfo(creation).Type as INamedTypeSymbol;
                if (type == null || !request.Targets.ContainsKey(type))
                {
                    continue;
                }

                if (model.GetSymbolInfo(creation).Symbol is not IMethodSymbol || creation.ArgumentList == null ||
                    creation.ArgumentList.Arguments.Any(a => model.GetTypeInfo(a.Expression).Type?.TypeKind == TypeKind.Dynamic))
                {
                    return new Result<RefactoringPlan>.Failure("Unresolved construction.");
                }

                var error = request.Shared ? Local(plan, request, creation) : Forward(model, request, creation);
                if (error != null)
                {
                    return new Result<RefactoringPlan>.Failure(error);
                }

                var arguments = creation.ArgumentList.Arguments;
                var position = request.Position ?? arguments.Count;
                var label = arguments.Any(a => a.NameColon != null) ? request.Name + ": " : "";
                var value = request.Shared ? request.Name : request.Argument;
                Insert(plan, creation.ArgumentList, arguments, position, label + value);
                request.Calls++;
            }
        }

        if (request.Context)
        {
            context.Append(plan, request);
        }

        var action = request.Create ? "created and wired" : "wired";
        var name = request.Type.Split('.').Last().Replace("global::", "");
        plan.Messages.Add($"Planned constructors: {request.Targets.Count}, call sites: {request.Calls}");
        var calls = request.Calls == 1 ? "1 call" : $"{request.Calls} calls";
        var summary = !request.Create && request.Targets.Count == 1
            ? $"added {name} to {request.Targets.Keys.First().Name} and updated {calls}"
            : $"{action} {name} into {calls}";
        plan.Summary.Add(summary);
        return Result<RefactoringPlan>.FromValidation(plan, request.Inputs.Count == 0 ? null : usage.Append(plan, request));
    }

    private string? Declare(RefactoringPlan plan, DependencyRequest request, ClassDeclarationSyntax node)
    {
        var name = request.Name;
        var field = "_" + name;
        var parameter = $"{request.Type} {name}";
        var newline = plan.Newline(node);
        if (node.ParameterList != null)
        {
            return Primary(plan, node, parameter, name);
        }

        if (node.DescendantTokens().Any(t => t.ValueText == field))
        {
            return $"Conflict with {field}.";
        }

        var constructor = node.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword));
        var position = request.Position ?? constructor?.ParameterList.Parameters.Count ?? 0;
        var fieldText = $"private readonly {request.Type} {field};";
        var assignment = $"{field} = {name};";
        if (constructor == null)
        {
            return NewConstructor(plan, request, node, fieldText, parameter, assignment);
        }

        if (constructor.Body == null || constructor.Initializer != null || position > constructor.ParameterList.Parameters.Count ||
            constructor.DescendantTokens().Any(t => t.ValueText == name))
        {
            return "Unsupported constructor parameters.";
        }

        var prefix = constructor.GetLeadingTrivia().ToFullString();
        var start = constructor.FullSpan.Start;
        var indent = Indent(constructor);
        var fieldLine = indent.Length == 0 ? fieldText + " " : indent + fieldText + newline;
        plan.Insert(constructor, start, fieldLine);
        var docError = Documentation(plan, request, constructor, position, prefix);
        if (docError != null)
        {
            return docError;
        }

        Insert(plan, constructor.ParameterList, constructor.ParameterList.Parameters, position, parameter);
        var brace = constructor.Body.OpenBraceToken;
        var spacing = brace.TrailingTrivia.ToFullString().Contains('\n') ? newline + indent + "    " : " ";
        plan.Insert(constructor, brace.Span.End, spacing + assignment);
        return null;
    }

    private string? Primary(RefactoringPlan plan, ClassDeclarationSyntax node, string parameter, string name)
    {
        if (node.ParameterList == null || node.DescendantTokens().Any(t => t.ValueText == name))
        {
            return "Primary constructor has a name conflict.";
        }

        var list = node.ParameterList;
        Insert(plan, list, list.Parameters, list.Parameters.Count, parameter);
        return null;
    }

    private string? NewConstructor(
        RefactoringPlan plan,
        DependencyRequest request,
        ClassDeclarationSyntax node,
        string field,
        string parameter,
        string assignment)
    {
        if (request.Position > 0 || request.Documentation != null)
        {
            return "Invalid parameter options.";
        }

        var newline = plan.Newline(node);
        var text = $"{newline}    {field}{newline}{newline}    public {node.Identifier}({parameter}){newline}    {{{newline}        {assignment}{newline}    }}{newline}";
        plan.Insert(node, node.OpenBraceToken.Span.End, text);
        return null;
    }

    private string? Documentation(
        RefactoringPlan plan,
        DependencyRequest request,
        ConstructorDeclarationSyntax constructor,
        int position,
        string prefix)
    {
        if (!prefix.Contains("<param") && request.Documentation == null)
        {
            return null;
        }

        var pattern = """(?m)^([ \t]*)/// <param name="([^"]+)">[^\r\n]*?</param>[ \t]*\r?\n""";
        var matches = Regex.Matches(prefix, pattern);
        var names = constructor.ParameterList.Parameters.Select(p => p.Identifier.ValueText);
        if (matches.Count == 0 || !names.SequenceEqual(matches.Select(m => m.Groups[2].Value)) ||
            Regex.Matches(prefix, "<param").Count != matches.Count)
        {
            return "Expected ordered parameter documentation.";
        }

        var offset = position == matches.Count ? matches[^1].Index + matches[^1].Length : matches[position].Index;
        var escaped = SecurityElement.Escape(request.Documentation);
        var newline = plan.Newline(constructor);
        var text = $"{matches[0].Groups[1].Value}/// <param name=\"{request.Name}\">{escaped}</param>{newline}";
        plan.Insert(constructor, constructor.FullSpan.Start + offset, text);
        return null;
    }

    private string Indent(SyntaxNode node)
    {
        var text = node.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(node.SpanStart);
        var prefix = line.ToString()[..(node.SpanStart - line.Start)];
        return string.IsNullOrWhiteSpace(prefix) ? prefix : "";
    }

    private void Insert<T>(
        RefactoringPlan plan,
        SyntaxNode list,
        SeparatedSyntaxList<T> items,
        int index,
        string text) where T : SyntaxNode
    {
        if (index < items.Count)
        {
            plan.Insert(list, items[index].SpanStart, text + ", ");
            return;
        }

        var position = items.Count == 0 ? list.SpanStart + 1 : items.Last().Span.End;
        var prefix = items.Count == 0 ? "" : ", ";
        plan.Insert(list, position, prefix + text);
    }

    private string? Forward(SemanticModel model, DependencyRequest request, BaseObjectCreationExpressionSyntax creation)
    {
        var expression = SyntaxFactory.ParseExpression(request.Argument);
        var receiver = expression is MemberAccessExpressionSyntax member ? member.Expression : expression;
        var source = model.GetSpeculativeSymbolInfo(creation.SpanStart, receiver, SpeculativeBindingOption.BindAsExpression).Symbol;
        if (source is not (IFieldSymbol or IParameterSymbol or ILocalSymbol))
        {
            return "Expected a parameter, field or local.";
        }

        var symbol = model.GetSpeculativeSymbolInfo(creation.SpanStart, expression, SpeculativeBindingOption.BindAsExpression).Symbol;
        if (expression != receiver && symbol is not IPropertySymbol { IsStatic: false, GetMethod: not null, RefKind: RefKind.None })
        {
            return "Expected a readable instance property.";
        }

        var type = model.GetSpeculativeTypeInfo(creation.SpanStart, expression, SpeculativeBindingOption.BindAsExpression).Type;
        return type == null || type.TypeKind is TypeKind.Dynamic or TypeKind.Error ? "Unresolved forwarded value." : null;
    }

    private string? Local(RefactoringPlan plan, DependencyRequest request, BaseObjectCreationExpressionSyntax creation)
    {
        var statement = creation.FirstAncestorOrSelf<StatementSyntax>();
        var direct = creation.Parent is ReturnStatementSyntax || creation.Parent is EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax };
        if (!direct || statement?.Parent is not BlockSyntax { Parent: BaseMethodDeclarationSyntax method } block)
        {
            return "Choose direct constructions in a method or constructor block.";
        }

        var existing = request.Statements.Any(s => s.Parent == block);
        request.Statements.Add(statement);
        if (existing)
        {
            return null;
        }

        if (method.DescendantTokens().Any(t => t.ValueText == request.Name))
        {
            return "Shared local name conflict.";
        }

        var indent = Indent(statement);
        var suffix = indent.Length == 0 ? " " : plan.Newline(statement) + indent;
        plan.Insert(statement, statement.SpanStart, $"var {request.Name} = new {request.Type}();{suffix}");
        return null;
    }
}
