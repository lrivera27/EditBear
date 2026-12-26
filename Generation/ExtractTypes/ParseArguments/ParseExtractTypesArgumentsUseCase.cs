namespace EditBear.Generation;

public class ParseExtractTypesArgumentsUseCase
{
    internal const string MissingSources = "Supply one or more .cs sources.";
    private const string AllFlag = "--all";

    public ParseExtractTypesArgumentsResult Execute(List<string> args, bool enums)
    {
        // Skip the optional --all flag and require a source argument
        var extractAll = RequestsAllTypes(args, enums);
        var firstSource = extractAll ? 1 : 0;

        if (firstSource >= args.Count)
        {
            return new() { Error = MissingSources };
        }

        // Build the request from source groups and stop at the first error
        var request = new ExtractTypesRequest { Enums = enums };
        var error = ParseSourceGroups(args, firstSource, extractAll, request);

        if (error != null)
        {
            return new() { Error = error };
        }

        // Return the complete request for extraction planning
        return new() { Request = request };
    }

    private bool RequestsAllTypes(List<string> args, bool enums)
    {
        return !enums && args.FirstOrDefault() == AllFlag;
    }

    private string? ParseSourceGroups(
        List<string> args,
        int firstSource,
        bool extractAll,
        ExtractTypesRequest request)
    {
        ExtractionSource? current = null;

        for (var index = firstSource; index < args.Count; index++)
        {
            var argument = args[index];
            var isSource = argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

            if (!isSource && current?.Names is { } names)
            {
                names.Add(argument);

                continue;
            }

            if (!isSource)
            {
                return "Expected a .cs source.";
            }

            var error = ValidateSourceNames(current, request.Enums);

            if (error != null)
            {
                return error;
            }

            current = new ExtractionSource { Path = argument, Names = extractAll ? null : [] };
            request.Sources.Add(current);
        }

        return ValidateSourceNames(current, request.Enums);
    }

    private string? ValidateSourceNames(ExtractionSource? source, bool enums)
    {
        if (source?.Names is not [])
        {
            return null;
        }

        var noun = enums ? "enum" : "type";

        return $"Supply at least one {noun} per source.";
    }
}
