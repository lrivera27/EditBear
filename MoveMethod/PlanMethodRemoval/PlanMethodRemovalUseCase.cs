using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.MoveMethod;

internal class PlanMethodRemovalUseCase
{
    public PlannedSourceEdit Execute(string path, string selector, out string declaration)
    {
        var methodText = string.Empty;
        var plan = new PlanSourceEditUseCase().Execute(path, source => Remove(source, selector, out methodText));
        declaration = methodText;
        return plan;
    }

    private static SourceEditContent Remove(string source, string selector, out string declaration)
    {
        declaration = string.Empty;
        if (!CSharpMethod.TryFind(source, selector, out var method, out var error))
        {
            return new SourceEditContent { Error = error };
        }

        if (method.Parent is not ClassDeclarationSyntax || method.ExplicitInterfaceSpecifier != null
            || method.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            return new SourceEditContent { Error = "Choose an ordinary class method." };
        }

        var line = method.SyntaxTree.GetText().Lines.GetLineFromPosition(method.SpanStart);
        var indent = SourceIndentation.Leading(line);
        var lines = method.ToFullString().ReplaceLineEndings("\n").Split('\n');
        declaration = string.Join("\n", lines.Select(part =>
            part.StartsWith(indent, StringComparison.Ordinal) ? part[indent.Length..] : part));

        return new SourceEditContent { RemainingSource = source.Remove(method.FullSpan.Start, method.FullSpan.Length) };
    }
}
