namespace EditBear.Generation;

public class ParseExtractTypesArgumentsUseCase : IUseCase<ExtractTypesArguments, List<ExtractionSource>>
{
    private const string AllFlag = "--all";

    public Result<List<ExtractionSource>> Execute(ExtractTypesArguments request)
    {
        // Only type extraction accepts --all before the first source
        var args = request.Arguments;
        var extractAll = !request.Enums && args.FirstOrDefault() == AllFlag;
        var firstSource = extractAll ? 1 : 0;

        if (firstSource >= args.Count)
            return new Result<List<ExtractionSource>>.Failure("Supply one or more .cs sources.");

        // Require every named group to be complete before opening any files
        return ParseSourceGroups(args, firstSource, extractAll, request.Enums);
    }

    private Result<List<ExtractionSource>> ParseSourceGroups(
        List<string> args,
        int firstSource,
        bool extractAll,
        bool enums)
    {
        var sources = new List<ExtractionSource>();
        var noun = enums ? "enum" : "type";
        var index = firstSource;

        while (index < args.Count)
        {
            var path = args[index];

            if (!IsSource(path))
                return new Result<List<ExtractionSource>>.Failure("Expected a .cs source.");

            index++;
            var firstName = index;

            if (!extractAll)
                index = FindNextSource(args, firstName);

            if (!extractAll && firstName == index)
                return new Result<List<ExtractionSource>>.Failure($"Supply at least one {noun} per source.");

            var names = extractAll ? null : args[firstName..index];
            sources.Add(new ExtractionSource { Path = path, Names = names, Enums = enums });
        }

        return new Result<List<ExtractionSource>>.Success(sources);
    }

    private int FindNextSource(List<string> args, int firstName)
    {
        var nextSource = args.FindIndex(firstName, IsSource);

        return nextSource < 0 ? args.Count : nextSource;
    }

    private bool IsSource(string argument) => argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
}
