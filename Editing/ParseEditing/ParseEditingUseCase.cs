namespace EditBear.Editing;

public class ParseEditingUseCase : IUseCase<ParseEditingRequest, EditingRequest>
{
    public Result<EditingRequest> Execute(ParseEditingRequest input)
    {
        // Resolve the mode and ordered switches before consuming file names
        var mode = input.Arguments.LastOrDefault();
        var missing = mode is not ("--apply" or "--preview");
        var arguments = input.Arguments
            .Skip(1)
            .SkipLast(missing ? 0 : 1);
        var reader = new EditArguments(arguments, input.PlannedPaths);
        var request = new EditingRequest
        {
            Apply = mode == "--apply",
            MissingMode = missing,
            Check = reader.Take("--check"),
            ProjectReferences = reader.Take("--project-references"),
            Format = reader.Take("--check-format"),
            Details = reader.Take("--details"),
            Compact = reader.Take("--compact")
        };

        if (request.Compact && mode != "--preview")
            return new Result<EditingRequest>.Failure("--compact requires --preview.", request);

        // Resolve each group in order, preserving the mode for failure reporting
        var parsed = ReadGroups(reader, input.Root, request.Apply);

        if (parsed is not Result<List<EditingGroup>>.Success { Value: var groups })
        {
            var failure = parsed.PropagateFailure<EditingRequest>();

            return new Result<EditingRequest>.Failure(failure.Error, request);
        }

        // Explicit constructor positions also require a compiler check
        request.Groups = groups;
        request.Check |= groups
            .SelectMany(group => group.Operations)
            .Any(operation => operation.Position != null);

        return new Result<EditingRequest>.Success(request);
    }

    private Result<List<EditingGroup>> ReadGroups(EditArguments reader, string? root, bool apply)
    {
        var groups = new List<EditingGroup>();

        do
        {
            var paths = reader.ReadPaths(root);

            if (paths is not Result<List<string>>.Success { Value: var files })
                return paths.PropagateFailure<List<EditingGroup>>();

            var operations = reader.ReadOperations(files.Count, groups.Count + 1, apply);

            if (operations is not Result<List<EditOperation>>.Success { Value: var edits })
                return operations.PropagateFailure<List<EditingGroup>>();

            groups.Add(new EditingGroup { Paths = files, Operations = edits });
        }
        while (reader.Take("--next"));

        return new Result<List<EditingGroup>>.Success(groups);
    }
}
