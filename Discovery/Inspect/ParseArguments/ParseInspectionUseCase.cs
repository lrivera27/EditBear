namespace EditBear.Discovery.Inspect;

public class ParseInspectionUseCase : IUseCase<List<string>, List<InspectionRequest>>
{
    private const int FolderLimit = 12;
    private const string NextFlag = "--next";
    private const string InFlag = "--in";
    private const string AroundFlag = "--around";
    private const string CommentsFlag = "--comments";
    private const string ConstructorFlag = "--constructor";
    private const string FieldFlag = "--field";
    private const string OverloadsFlag = "--overloads";
    private const string OutlineFlag = "--outline";
    private const string Usage = "inspect File [Method] --around Text or inspect Files --in Method. Use a nonblank method name with --overloads. Try inspect with just the file path.";

    public Result<List<InspectionRequest>> Execute(List<string> args)
    {
        if (args is not ["inspect", _, ..])
            return new Result<List<InspectionRequest>>.Failure(Usage);

        // Expand a single folder into source file outlines
        if (args.Count == 2 && Directory.Exists(args[1]))
            return PlanFolderOutlines(args[1]);

        // Split file arguments at each --next
        var groups = SplitIntoGroups(args);

        // Collect inspection requests in argument order
        var requests = new List<InspectionRequest>();

        foreach (var group in groups)
        {
            var files = ParseGroup(group);

            if (files == null)
                return new Result<List<InspectionRequest>>.Failure(Usage);

            requests.AddRange(files);
        }

        return new Result<List<InspectionRequest>>.Success(requests);
    }

    private Result<List<InspectionRequest>> PlanFolderOutlines(string folder)
    {
        var files = Directory
            .EnumerateFiles(folder)
            .Where(path => path.HasSourceFileExtension())
            .Where(path =>
            {
                var attributes = File.GetAttributes(path);

                return !attributes.HasFlag(FileAttributes.ReparsePoint);
            })
            .Take(FolderLimit + 1)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count is 0 or > FolderLimit)
            return new Result<List<InspectionRequest>>.Failure($"Select 1 to {FolderLimit} source files or use find Name.");

        var requests = files
            .Select(path => new InspectionRequest { Path = path, Outline = true })
            .ToList();

        return new Result<List<InspectionRequest>>.Success(requests);
    }

    private IEnumerable<List<string>> SplitIntoGroups(List<string> args)
    {
        var start = 1;
        var next = args.IndexOf(NextFlag, start);

        while (next >= 0)
        {
            yield return args[start..next];

            start = next + 1;
            next = args.IndexOf(NextFlag, start);
        }

        yield return args[start..];
    }

    private List<InspectionRequest>? ParseGroup(List<string> group)
    {
        var paths = group
            .TakeWhile(path => path.HasSourceFileExtension())
            .ToList();

        if (paths.Count == 0)
            return null;

        var options = group[paths.Count..];

        if (options is [InFlag, _, ..] or [CommentsFlag])
            return ParseSharedOptions(paths, options);

        return ParseIndividualFiles(group);
    }

    private List<InspectionRequest>? ParseSharedOptions(List<string> paths, List<string> options)
    {
        var requests = new List<InspectionRequest>();
        var requiresMethod = options[0] == InFlag;
        var fileOptions = requiresMethod ? options[1..] : options;

        foreach (var path in paths)
        {
            var request = ParseFile(path, fileOptions);

            if (request == null)
                return null;

            if (requiresMethod && request.Names.Count != 1)
                return null;

            requests.Add(request);
        }

        return requests;
    }

    private List<InspectionRequest>? ParseIndividualFiles(List<string> group)
    {
        var requests = new List<InspectionRequest>();
        var index = 0;

        while (index < group.Count)
        {
            var path = group[index++];
            var first = index;
            index = FindNextFile(group, first);
            var options = group[first..index];
            var request = ParseFile(path, options);

            if (request == null)
                return null;

            requests.Add(request);
        }

        return requests;
    }

    private int FindNextFile(List<string> group, int index)
    {
        // The text after --around can look like a source path
        while (index < group.Count && (group[index - 1] == AroundFlag || !group[index].HasSourceFileExtension()))
        {
            index++;
        }

        return index;
    }

    private InspectionRequest? ParseFile(string path, List<string> options)
    {
        var request = CreateRequest(path, options);

        if (request.Names.Any(IsInvalidName))
            return null;

        if (IsInvalidSearchText(request.Around))
            return null;

        request.Overloads |= request.Names.Any(HasNameWildcard);

        if (!HasCompatibleOptions(request))
            return null;

        return request;
    }

    private InspectionRequest CreateRequest(string path, List<string> options)
    {
        if (options is [ConstructorFlag or FieldFlag or OverloadsFlag, var name])
        {
            return new InspectionRequest
            {
                Path = path,
                Constructor = options[0] == ConstructorFlag,
                Field = options[0] == FieldFlag,
                Overloads = options[0] == OverloadsFlag,
                Names = [name]
            };
        }

        if (options is [.. var scoped, AroundFlag, var text])
            return new InspectionRequest { Path = path, Around = text, Names = scoped };

        if (options is [.. var methods, CommentsFlag])
            return new InspectionRequest { Path = path, Comments = true, Names = methods };

        var explicitOutline = options is [OutlineFlag, ..];

        return new InspectionRequest
        {
            Path = path,
            Outline = options.Count == 0 || explicitOutline,
            Names = explicitOutline ? options[1..] : options
        };
    }

    private bool IsInvalidName(string value)
    {
        return string.IsNullOrWhiteSpace(value) || value.StartsWith("--");
    }

    private bool IsInvalidSearchText(string? text)
    {
        return text != null && (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(['\r', '\n']) >= 0);
    }

    private bool HasNameWildcard(string value)
    {
        var name = value.Split('(')[0];

        return name.IndexOfAny(['*', '?']) >= 0;
    }

    private bool HasCompatibleOptions(InspectionRequest request)
    {
        var excerpt = request.Around != null || request.Comments;

        if (excerpt && request.Names.Count > 1)
            return false;

        if (!request.Overloads)
            return true;

        var singleMethod = request.Names.Count == 1 && !request.Field && !request.Constructor;
        var fullBody = !excerpt && !request.Outline;

        return singleMethod && fullBody && !request.Names[0].Contains('(');
    }
}
