using System.Diagnostics;
using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommand(
    InspectOrchestrator inspectOrchestrator,
    ParseDefinitionsArgumentsUseCase parseDefinitionsArguments,
    DefinitionsOrchestrator definitionsOrchestrator,
    ReportDefinitionsUseCase reportDefinitions,
    ParseLookupUseCase parseLookup,
    LookupOrchestrator lookupOrchestrator,
    ParseDefinitionUseCase parseDefinition,
    DefinitionOrchestrator definitionOrchestrator,
    FocusOrchestrator focusOrchestrator,
    ProjectMapOrchestrator projectMapOrchestrator,
    TextReader? input,
    TextWriter output,
    TextWriter error)
{
    internal const string DefinitionsName = "definitions";
    internal const string DefinitionName = "definition";
    internal const string ReferencesName = "references";
    internal const string CallersName = "callers";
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
        try
        {
            return arguments switch
            {
                ["inspect", ..] => Inspect(arguments),
                [DefinitionsName, ..] => Definitions(arguments),
                [FindName or ReferencesName or CallersName, ..] => Lookup(arguments),
                [DefinitionName, ..] => Definition(arguments),
                [FocusName, ..] => Focus(arguments),
                [MapName, ..] => Map(arguments),
                _ => ReportError("Expected a discovery command.")
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace.TraceError("Unexpected discovery failure: {0}", exception);

            return ReportError("Discovery failed unexpectedly.");
        }
    }

    private int Inspect(List<string> arguments)
    {
        // Inspect the requested files and members
        var result = inspectOrchestrator.Orchestrate(arguments);

        if (result is Result<InspectionResult>.Failure failure)
        {
            WriteInspection(failure.PartialOutput);

            return ReportError(failure.Error);
        }

        if (result is Result<InspectionResult>.Success success)
        {
            var text = string.Join(Environment.NewLine, success.Value.Lines);
            WriteInspection(text);

            return Success;
        }

        throw new UnreachableException();
    }

    private void WriteInspection(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            output.WriteLine(text);
        }
    }

    private int Definitions(List<string> arguments)
    {
        // Parse the declaration names and search options
        var parsed = parseDefinitionsArguments.Execute(arguments);

        if (parsed is not Result<DefinitionsRequest>.Success { Value: var request })
        {
            return ReportFailure(parsed);
        }

        // Scan the requested files for declarations
        var scan = definitionsOrchestrator.Orchestrate(request);
        var report = new ReportDefinitionsRequest { Query = request, Scan = scan };

        // Report partial matches before the first read failure, without printing incomplete totals
        var reported = reportDefinitions.Execute(report);

        if (reported is not Result<Unit>.Success)
        {
            return ReportFailure(reported);
        }

        return Success;
    }

    private int Lookup(List<string> arguments)
    {
        // Parse the selectors, search path and options
        var request = parseLookup.Execute(arguments);

        // Look up the requested names or symbols
        var matches = lookupOrchestrator.Orchestrate(request);

        return Report(matches);
    }

    private int Definition(List<string> arguments)
    {
        // Parse the source position and optional calling project
        var request = parseDefinition.Execute(arguments);

        // Resolve the symbol at the requested position
        var result = definitionOrchestrator.Orchestrate(request);

        return Report(result);
    }

    private int Report(Result<LookupResult> matches)
    {
        if (matches is Result<LookupResult>.Success success)
        {
            output.Write(success.Value.Text);

            return Success;
        }

        if (matches is Result<LookupResult>.Failure failure)
        {
            return ReportFailure(failure);
        }

        throw new UnreachableException();
    }

    private int Map(List<string> arguments)
    {
        var root = arguments.Count == 2 ? arguments[1] : ".";

        if (arguments.Count > 2 || !Directory.Exists(root))
        {
            return ReportError("Usage: map [directory]");
        }

        var directory = new DirectoryInfo(root);

        // Map projects to their declared dependencies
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

        // Find source excerpts that match the terms or task description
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

    private int ReportFailure<T>(Result<T> outcome) where T : notnull
    {
        if (outcome is not Result<T>.Failure failure)
        {
            throw new UnreachableException();
        }

        if (failure.PartialOutput != null)
        {
            output.Write(failure.PartialOutput);
        }

        return ReportError(failure.Error);
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);

        return Failure;
    }
}
