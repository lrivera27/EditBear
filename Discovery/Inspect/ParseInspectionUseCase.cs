namespace EditBear.Discovery.Inspect;

public class ParseInspectionUseCase
{
    private const int FolderLimit = 12;
    private const string Usage = "inspect File [Method] --around Text or inspect Files --in Method. Use a nonblank method name with --overloads. Try inspect with just the file path.";

    public InspectionPlan Execute(List<string> args)
    {
        var plan = new InspectionPlan();
        if (args.Count == 2 && Directory.Exists(args[1]))
        {
            return Folder(args[1]);
        }

        var start = 1;
        while (true)
        {
            var next = args.IndexOf("--next", start);
            var end = next < 0 ? args.Count : next;
            var group = args[start..end];
            plan.Error = ParseGroup(group, plan.Requests);
            if (plan.Error != null || next < 0)
            {
                return plan;
            }

            start = next + 1;
        }
    }

    private InspectionPlan Folder(string folder)
    {
        var files = Directory.EnumerateFiles(folder)
            .Where(IsSource)
            .Where(path => !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            .Take(FolderLimit + 1)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count is 0 or > FolderLimit)
        {
            return new InspectionPlan { Error = "Select 1 to 12 source files or use find Name." };
        }

        var requests = files.Select(path => new InspectionRequest { Path = path, Outline = true }).ToList();
        return new InspectionPlan { Requests = requests };
    }

    private bool IsSource(string name)
    {
        return name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
    }

    private string? ParseGroup(List<string> group, List<InspectionRequest> requests)
    {
        var paths = group.TakeWhile(IsSource).ToList();
        if (paths.Count == 0)
        {
            return Usage;
        }

        var rest = group[paths.Count..];
        if (rest is ["--in", _, ..] || rest is ["--comments"])
        {
            var options = rest[0] == "--in" ? rest[1..] : rest;
            foreach (var path in paths)
            {
                var request = ParseFile(path, options);
                if (request == null || (rest[0] == "--in" && request.Names.Count != 1))
                {
                    return Usage;
                }

                requests.Add(request);
            }

            return null;
        }

        var index = 0;
        while (index < group.Count)
        {
            var path = group[index++];
            var first = index;
            while (index < group.Count && (group[index - 1] == "--around" || !IsSource(group[index])))
            {
                index++;
            }

            var options = group[first..index];
            var request = ParseFile(path, options);
            if (request == null)
            {
                return Usage;
            }

            requests.Add(request);
        }

        return null;
    }

    private InspectionRequest? ParseFile(string path, List<string> options)
    {
        var request = new InspectionRequest { Path = path, Outline = options.Count == 0 };
        if (options is ["--constructor" or "--field" or "--overloads", var name])
        {
            request.Constructor = options[0] == "--constructor";
            request.Field = options[0] == "--field";
            request.Overloads = options[0] == "--overloads";
            request.Names = [name];
        }
        else if (options is [.. var scoped, "--around", var text])
        {
            request.Around = text;
            request.Names = scoped;
        }
        else if (options is [.. var methods, "--comments"])
        {
            request.Comments = true;
            request.Names = methods;
        }
        else
        {
            request.Outline = request.Outline || options is ["--outline", ..];
            request.Names = request.Outline && options.Count > 0 ? options[1..] : options;
        }

        if (request.Names.Any(value => string.IsNullOrWhiteSpace(value) || value.StartsWith("--")))
        {
            return null;
        }

        if (request.Around != null && (string.IsNullOrWhiteSpace(request.Around) || request.Around.IndexOfAny(['\r', '\n']) >= 0))
        {
            return null;
        }

        request.Overloads |= request.Names.Any(value => value.Split('(')[0].IndexOfAny(['*', '?']) >= 0);
        var excerpt = request.Around != null || request.Comments;
        if (excerpt && request.Names.Count > 1)
        {
            return null;
        }

        if (request.Overloads && (request.Names.Count != 1 || excerpt || request.Outline
            || request.Field || request.Constructor || request.Names[0].Contains('(')))
        {
            return null;
        }

        return request;
    }
}
