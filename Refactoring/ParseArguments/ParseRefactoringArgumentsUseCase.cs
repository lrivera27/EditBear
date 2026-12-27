namespace EditBear.Refactoring;

public class ParseRefactoringArgumentsUseCase : IUseCase<List<string>, ParseRefactoringArgumentsResult>
{
    public Result<ParseRefactoringArgumentsResult> Execute(List<string> arguments)
    {
        // Require one final mode for the entire operation
        if (arguments.Count < 3 || arguments[^1] is not ("--apply" or "--preview" or "--diff"))
            return new Result<ParseRefactoringArgumentsResult>.Failure("Invalid refactoring. Specify --apply, --preview or --diff.");

        // Resolve a trailing project root before interpreting operation arguments
        var options = arguments[..^1];
        var explicitRoot = options.Count >= 3 && options[^2] == "--root";
        var root = explicitRoot ? options[^1] : ".";

        if (explicitRoot)
            options = options[..^2];

        // Only a refactor command treats --then as a step separator
        var steps = SplitSteps(options);
        var result = new ParseRefactoringArgumentsResult
        {
            Root = root,
            Apply = arguments[^1] == "--apply",
            Diff = arguments[^1] == "--diff",
            Steps = steps
        };

        return new Result<ParseRefactoringArgumentsResult>.Success(result);
    }

    private List<List<string>> SplitSteps(List<string> options)
    {
        if (options[0] != "refactor")
            return [options];

        var steps = new List<List<string>>();
        var start = 1;

        while (start < options.Count)
        {
            var separator = options.IndexOf("--then", start);

            if (separator < 0)
            {
                steps.Add(options[start..]);

                return steps;
            }

            // Keep malformed steps in place so earlier errors retain priority
            if (separator == start || separator == options.Count - 1)
                break;

            steps.Add(options[start..separator]);
            start = separator + 1;
        }

        steps.Add([]);

        return steps;
    }
}
