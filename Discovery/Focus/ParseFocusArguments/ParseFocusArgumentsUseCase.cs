namespace EditBear.Discovery;

public class ParseFocusArgumentsUseCase(TextReader? input) : IUseCase<List<string>, FocusRequest>
{
    private const string TaskFlag = "--task";
    private const string RootFlag = "--root";

    public Result<FocusRequest> Execute(List<string> arguments)
    {
        if (arguments is not ["focus", ..])
        {
            return new Result<FocusRequest>.Failure(ParseFocusQueryUseCase.Usage);
        }

        // Separate the optional checkout root from the search terms
        var terms = arguments[1..];
        var path = ".";

        if (terms is [.., RootFlag, var folder])
        {
            path = folder;
            terms = terms[..^2];
        }

        if (!Directory.Exists(path))
        {
            return new Result<FocusRequest>.Failure(ParseFocusQueryUseCase.Usage);
        }

        var directory = new DirectoryInfo(path);

        // Keep literal searches independent of standard input
        if (terms is not [TaskFlag])
        {
            var request = new FocusRequest { Directory = directory, Terms = terms };

            return new Result<FocusRequest>.Success(request);
        }

        if (input == null)
        {
            return new Result<FocusRequest>.Failure(ParseFocusQueryUseCase.Usage);
        }

        // Read one extra character to distinguish a full description from a truncated one
        var buffer = new char[ParseFocusQueryUseCase.MaximumTaskLength + 1];
        var length = input.ReadBlock(buffer, 0, buffer.Length);
        var description = new string(buffer, 0, length);
        var task = new FocusRequest { Directory = directory, Description = description };

        return new Result<FocusRequest>.Success(task);
    }
}
