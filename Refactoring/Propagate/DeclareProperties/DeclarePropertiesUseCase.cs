using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DeclarePropertiesUseCase(PropagationLayout layout) : IUseCase<DeclarePropertiesRequest, DeclarePropertiesResult>
{
    public Result<DeclarePropertiesResult> Execute(DeclarePropertiesRequest request)
    {
        // Render each property once, preserving its optional initializer
        var properties = request.Properties.Values
            .Select(RenderProperty)
            .ToList();
        var names = request.Properties.Keys.ToList();
        var edits = new List<RefactoringEdit>();

        // Reserve every new member on both classes in argument order
        foreach (var model in request.Models)
        {
            if (names.Any(name => model.Type.GetMembers(name).Length != 0))
                return new Result<DeclarePropertiesResult>.Failure($"Existing property on {model.Type}.");

            // Insert all declarations together using the class's line endings
            var newline = request.Project.Newline(model.Declaration);
            var edit = Insert(model.Declaration, properties, newline);
            edits.Add(edit);
        }

        // Keep the property names and class edits together for the step summary
        var result = new DeclarePropertiesResult { Edits = edits, Names = names };

        return new Result<DeclarePropertiesResult>.Success(result);
    }

    private string RenderProperty(VariableDeclarationSyntax field)
    {
        var variable = field.Variables[0];
        var name = variable.Identifier.ValueText;
        var value = variable.Initializer == null ? "" : " " + variable.Initializer + ";";

        return $"public {field.Type} {name} {{ get; set; }}{value}";
    }

    private RefactoringEdit Insert(ClassDeclarationSyntax model, List<string> properties, string newline)
    {
        var indent = layout.MultilineIndent(model, model.OpenBraceToken, model.CloseBraceToken);

        if (indent == null)
        {
            var separator = newline + PropagationLayout.Indent;
            var declarations = string.Join(separator, properties);

            return RefactoringEdit.Insert(model, model.CloseBraceToken.SpanStart, separator + declarations + newline);
        }

        var prefix = newline + indent;
        var members = string.Join(prefix, properties);

        return RefactoringEdit.Insert(model, model.OpenBraceToken.Span.End, prefix + members);
    }
}
