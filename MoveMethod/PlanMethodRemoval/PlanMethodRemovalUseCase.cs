using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.MoveMethod;

internal class PlanMethodRemovalUseCase(PlanSourceEditUseCase planSourceEdit)
{
    public MethodRemovalPlan Execute(string path, string selector)
    {
        var declaration = string.Empty;
        var edit = planSourceEdit.Execute(path, source =>
        {
            var lookup = CSharpMethod.Find(source, selector);
            if (lookup.Node is not { } method)
            {
                return new SourceEditContent { Error = lookup.Error };
            }

            if (method.Parent is not ClassDeclarationSyntax || method.ExplicitInterfaceSpecifier != null
                || method.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return new SourceEditContent { Error = "Choose an ordinary class method." };
            }

            declaration = Unindent(method);
            return new SourceEditContent { RemainingSource = source.Remove(method.FullSpan.Start, method.FullSpan.Length) };
        });

        return new MethodRemovalPlan { Edit = edit, Declaration = declaration };
    }

    private static string Unindent(MethodDeclarationSyntax method)
    {
        var line = method.SyntaxTree.GetText().Lines.GetLineFromPosition(method.SpanStart);
        var indent = SourceIndentation.Leading(line);
        var lines = method.ToFullString().ReplaceLineEndings("\n").Split('\n');
        var unindented = lines.Select(part =>
            part.StartsWith(indent, StringComparison.Ordinal) ? part[indent.Length..] : part);
        return string.Join("\n", unindented);
    }
}
