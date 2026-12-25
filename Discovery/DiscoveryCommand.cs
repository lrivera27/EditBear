namespace EditBear.Discovery;

public class DiscoveryCommand(
    FindOrchestrator findOrchestrator,
    FocusOrchestrator focusOrchestrator,
    ProjectMapOrchestrator projectMapOrchestrator,
    TextReader? input,
    TextWriter output,
    TextWriter error)
{
    internal const string FindName = "find";
    internal const string FocusName = "focus";
    internal const string MapName = "map";
    private const string TaskFlag = "--task";
    private const string FocusUsage = "Usage: focus Name [more terms] [--root directory]. Use 1 to 8 short literals or pipe a short description to focus --task.";
    private const string RootFlag = "--root";
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        return arguments switch
        {
            [FindName, ..] => Find(arguments),
            [FocusName, ..] => Focus(arguments),
            [MapName, ..] => Map(arguments),
            _ => ReportError("Expected find, focus or map.")
        };
    }

    private int Find(List<string> arguments)
    {
        if (arguments is not [_, var name, var path] || string.IsNullOrWhiteSpace(name))
        {
            return ReportError("Usage: EditBear find <name> <file.cs>");
        }

        var result = findOrchestrator.Orchestrate(name, path);
        if (result.Error != null)
        {
            return ReportError(result.Error);
        }

        ReportMatches(path, name, result.Lines);
        return Success;
    }

    private int Map(List<string> arguments)
    {
        var root = arguments.Count == 2 ? arguments[1] : ".";
        if (arguments.Count > 2 || !Directory.Exists(root))
        {
            return ReportError("Usage: map [directory]");
        }

        var directory = new DirectoryInfo(root);
        var result = projectMapOrchestrator.Orchestrate(directory);
        if (result.Error != null)
        {
            return ReportError(result.Error);
        }

        foreach (var line in result.Projects)
        {
            output.WriteLine(line);
        }

        output.WriteLine($"Projects: {result.Projects.Count} (declared references only)");
        return Success;
    }

    private int Focus(List<string> arguments)
    {
        var request = ReadFocusRequest(arguments);
        if (request == null)
        {
            return ReportError(FocusUsage);
        }

        var result = focusOrchestrator.Orchestrate(request);
        if (result == null)
        {
            return ReportError(FocusUsage);
        }

        if (result.Error != null)
        {
            return ReportError(result.Error);
        }

        return ReportFocus(result);
    }

    private FocusRequest? ReadFocusRequest(List<string> arguments)
    {
        var terms = arguments[1..];
        var path = ".";
        if (terms is [.., RootFlag, var folder])
        {
            path = folder;
            terms = terms[..^2];
        }

        if (!Directory.Exists(path))
        {
            return null;
        }

        var directory = new DirectoryInfo(path);
        if (terms is not [TaskFlag])
        {
            return new FocusRequest { Directory = directory, Terms = terms };
        }

        if (input == null)
        {
            return null;
        }

        // Read one extra character to distinguish a full description from a truncated one
        var buffer = new char[ParseFocusQueryUseCase.MaximumTaskLength + 1];
        var length = input.ReadBlock(buffer, 0, buffer.Length);
        var description = new string(buffer, 0, length);
        return new FocusRequest { Directory = directory, Description = description };
    }

    private int ReportFocus(FocusResult result)
    {
        if (result.FirstSkippedFile is { } skipped)
        {
            var others = result.SkippedCount > 1 ? $" and {result.SkippedCount - 1} more" : string.Empty;
            error.WriteLine($"Unsupported encoding. Skipped '{skipped}'{others}.");
        }

        if (result.Matches.Count == 0)
        {
            return ReportError("No matching source. Try a shorter fragment of an existing name.");
        }

        var shown = new HashSet<string>();
        foreach (var match in result.Matches)
        {
            var context = shown.Add(match.Path) ? match.Context : string.Empty;
            output.WriteLine($"{match.Path}:{match.FirstLine}{context}");
            output.WriteLine(match.Text);
        }

        return Success;
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);
        return Failure;
    }

    private void ReportMatches(string path, string name, List<int> lines)
    {
        foreach (var line in lines)
        {
            output.WriteLine($"{path}:{line} class {name}");
        }

        output.WriteLine($"{name} declarations: {lines.Count}");
    }
}
