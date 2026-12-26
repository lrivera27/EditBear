using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class VerifyTypeMoveUseCase(TypeBindings bindings) : IUseCase<VerifyTypeMoveRequest, MovementPlan>
{
    public Result<MovementPlan> Execute(VerifyTypeMoveRequest request)
    {
        // Compare every rewritten source, including otherwise unchanged callers
        foreach (var entry in request.Projects)
        {
            var invalid = VerifyProject(entry.Key, entry.Value, request.ExpectedBindings);

            if (invalid != null)
                return new Result<MovementPlan>.Failure(invalid);
        }

        // Release the plan only after every project has passed
        return new Result<MovementPlan>.Success(request.Plan);
    }

    private string? VerifyProject(
        MovementProject project,
        CSharpCompilation compilation,
        Dictionary<string, List<string>> expected)
    {
        foreach (var tree in project.Trees.Values)
        {
            var model = compilation.GetSemanticModel(tree);
            var current = bindings.Read(model);

            if (!current.SequenceEqual(expected[tree.FilePath]))
                return $"Unexpected binding in '{tree.FilePath}'.";
        }

        return null;
    }
}
