using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class ParseMoveTypeUseCase : IUseCase<List<string>, ParseMoveTypeResult>
{
    private const string Usage = "Choose a destination namespace and list all projects.";

    public Result<ParseMoveTypeResult> Execute(List<string> arguments)
    {
        // Require both paths, a namespace and at least two project files
        if (arguments is not [var source, var target, "--namespace", var space, "--projects", _, _, ..])
            return new Result<ParseMoveTypeResult>.Failure(Usage);

        // Validate every segment of the destination namespace
        var parts = space.Split('.');

        if (parts.Any(part => !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None))
            return new Result<ParseMoveTypeResult>.Failure(Usage);

        // Separate the requested move from the project search scope
        var result = new ParseMoveTypeResult
        {
            Move = new PrepareTypeMoveRequest { Source = source, Target = target, Namespace = space },
            Projects = arguments[5..]
        };

        return new Result<ParseMoveTypeResult>.Success(result);
    }
}
