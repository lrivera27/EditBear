using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class ParseLookupUseCase
{
    public LookupRequest Execute(List<string> arguments, List<string> references)
    {
        if (arguments is ["definition", ..])
        {
            return ParseDefinition(arguments, references);
        }

        var args = arguments.Where(arg => arg is not ("--count" or "--exclude-tests")).ToList();
        var usage = $"Usage: {arguments[0]} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]";
        if (args.Count < 2 || args[1].StartsWith("--"))
        {
            return new() { Error = usage };
        }

        var request = new LookupRequest
        {
            Verb = args[0],
            CountOnly = arguments.Contains("--count"),
            ExcludeTests = arguments.Contains("--exclude-tests"),
            Selectors = [args[1]]
        };
        var index = 2;
        if (index < args.Count && !args[index].StartsWith("--"))
        {
            request.Path = args[index++];
        }

        while (index < args.Count)
        {
            if (args[index++] != "--next")
            {
                return new() { Error = usage };
            }

            if (index == args.Count || args[index].StartsWith("--"))
            {
                return new() { Error = "Expected a name after --next." };
            }

            request.Selectors.Add(args[index++]);
        }

        foreach (var selector in request.Selectors)
        {
            var failure = Validate(request, selector);
            if (failure != null)
            {
                return new() { Error = failure };
            }
        }

        if (references.Count > 0 && !request.RequiresBinding)
        {
            return new() { Error = "--reference requires a qualified lookup." };
        }

        return request;
    }

    private string? Validate(LookupRequest request, string selector)
    {
        if (Regex.IsMatch(selector, @"^@?[\p{L}_]\w*$"))
        {
            return null;
        }

        var name = selector.Split('(')[0].Split('.')[^1];
        if (request.Verb is "find" or "definitions")
        {
            return $"Use a bare name with {request.Verb}, for example {request.Verb} Load. Use references or callers for 'Store.Load(int)'.";
        }

        if (!Regex.IsMatch(selector, @"^(@?[\p{L}_]\w*\.)+@?[\w*?]+(\([^()]*\))?$"))
        {
            return $"Supply a name or a qualified selector such as Store.Load(int). Invalid selector: {selector}";
        }

        if (!request.CountOnly && name.IndexOfAny(['*', '?']) >= 0)
        {
            return "Qualified patterns require --count.";
        }

        return null;
    }

    private LookupRequest ParseDefinition(List<string> args, List<string> references)
    {
        if (args.Count is not (4 or 6) || (args.Count == 6 && args[4] != "--project") ||
            !int.TryParse(args[2], out var line) || line <= 0 ||
            !int.TryParse(args[3], out var column) || column <= 0)
        {
            return new() { Error = "Usage: definition File.cs line column [--project App.csproj]" };
        }

        if (args.Count == 6 && references.Count > 0)
        {
            return new() { Error = "--project cannot be used with --reference." };
        }

        return new()
        {
            Verb = args[0],
            Path = args[1],
            Line = line,
            Column = column,
            Project = args.Count == 6 ? args[5] : null
        };
    }
}
