using EditBear.Writing;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class PlanMethodImplementationUseCase(GenerationRules rules)
    : IUseCase<PlanMethodImplementationRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(PlanMethodImplementationRequest request)
    {
        // Preserve the original target text for replacement checks
        var resolution = request.Resolution;
        var source = resolution.Target.SyntaxTree.ToString();

        // Insert the interface signature and supplied body
        var changed = Insert(resolution.Target, resolution.Method, source, request.Body);
        var change = new SourceChange { Path = request.TargetPath, Original = source, Text = changed };
        var plan = new GenerationPlan { Changes = [change], MethodSelector = request.Selector };

        return new Result<GenerationPlan>.Success(plan);
    }

    private string Insert(ClassDeclarationSyntax target, MethodDeclarationSyntax method, string source, string body)
    {
        var newline = rules.Newline(source);
        var close = target.CloseBraceToken.SpanStart;
        var line = source.LastIndexOf('\n', close) + 1;
        var ownLine = string.IsNullOrWhiteSpace(source[line..close]);
        var indent = ownLine ? source[line..close] : "";
        var prefix = ownLine ? "" : newline;
        var member = indent + "    ";
        var lines = body
            .ReplaceLineEndings("\n")
            .Split('\n')
            .Select(x => member + "    " + x);
        var header = $"{member}public {method.ReturnType} {method.Identifier}{method.ParameterList}";
        var text = $"{prefix}{header}{newline}{member}{{{newline}{string.Join(newline, lines)}{newline}{member}}}{newline}";

        return source.Insert(ownLine ? line : close, text);
    }
}
