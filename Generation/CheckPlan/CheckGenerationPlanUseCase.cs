using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class CheckGenerationPlanUseCase : IUseCase<CheckGenerationPlanRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(CheckGenerationPlanRequest request)
    {
        try
        {
            // Check all edits together against the compilation that resolved the original source
            var updated = ApplyInMemory(request.Compilation, request.Plan);

            // Reject unresolved compiler errors before the plan can reach the writer
            var error = updated
                .GetDiagnostics()
                .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

            return Result<GenerationPlan>.FromValidation(request.Plan, error?.ToString());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private CSharpCompilation ApplyInMemory(CSharpCompilation compilation, GenerationPlan plan)
    {
        foreach (var change in plan.Changes)
        {
            var path = Path.GetFullPath(change.Path);
            var original = compilation.SyntaxTrees.FirstOrDefault(tree => string.Equals(tree.FilePath, path, SourcePaths.Comparison));
            var replacement = CSharpSyntaxTree.ParseText(change.Text, path: path);
            compilation = original == null
                ? compilation.AddSyntaxTrees(replacement)
                : compilation.ReplaceSyntaxTree(original, replacement);
        }

        return compilation;
    }
}
