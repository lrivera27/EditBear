using System.Diagnostics;
using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommand(
    InspectOrchestrator inspectOrchestrator,
    ParseDefinitionsArgumentsUseCase parseDefinitionsArguments,
    DefinitionsOrchestrator definitionsOrchestrator,
    DefinitionLocationFormatter definitionLocations,
    LookupOrchestrator lookupOrchestrator,
    DefinitionOrchestrator definitionOrchestrator,
    FocusOrchestrator focusOrchestrator,
    ProjectMapOrchestrator projectMapOrchestrator,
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
            return CommandFailure.Unexpected(exception, error, "Discovery failed unexpectedly.");
        }
    }

    private int Inspect(List<string> arguments)
    {
        // Inspect the selected files and members in request order
        var result = inspectOrchestrator.Orchestrate(arguments);

        if (result is Result<InspectionResult>.Failure failure)
        {
            WriteInspection(failure.PartialResult);

            return ReportError(failure.Error);
        }

        if (result is Result<InspectionResult>.Success success)
        {
            WriteInspection(success.Value);

            return Success;
        }

        throw new UnreachableException();
    }

    private void WriteInspection(InspectionResult? report)
    {
        if (report == null)
        {
            return;
        }

        var text = string.Join(Environment.NewLine, report.Lines);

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

        // Scan once and keep the original selector order for reporting
        var scan = definitionsOrchestrator.Orchestrate(request);

        return ReportDefinitions(request, scan);
    }

    private int ReportDefinitions(DefinitionsRequest request, Result<ScanDefinitionsResult> scan)
    {
        if (scan is Result<ScanDefinitionsResult>.Failure { PartialResult: { } partial } failure)
        {
            // An incomplete scan can only show earlier locations for the first selector
            WriteDefinitionLocations(partial.Matches[request.Names[0]], request.CountOnly);

            return ReportError($"Search incomplete. {failure.Error}");
        }

        if (scan is not Result<ScanDefinitionsResult>.Success { Value: var result })
        {
            return ReportFailure(scan);
        }

        // Only a completed scan has reliable totals
        foreach (var name in request.Names)
        {
            var matches = result.Matches[name];
            WriteDefinitionLocations(matches, request.CountOnly);
            output.WriteLine($"{name} name candidates: {matches.Count}");
        }

        return Success;
    }

    private void WriteDefinitionLocations(DefinitionMatches matches, bool countOnly)
    {
        if (countOnly)
        {
            return;
        }

        var lines = definitionLocations.FormatLocations(matches.Locations);

        foreach (var line in lines)
        {
            output.WriteLine(line);
        }
    }

    private int Lookup(List<string> arguments)
    {
        // Look up the requested names or symbols
        var matches = lookupOrchestrator.Orchestrate(arguments);

        return Report(matches);
    }

    private int Definition(List<string> arguments)
    {
        // Resolve the symbol at the requested position
        var result = definitionOrchestrator.Orchestrate(arguments);

        return Report(result);
    }

    private int Report(Result<LookupResult> matches)
    {
        if (matches is Result<LookupResult>.Success success)
        {
            output.Write(success.Value.Text);

            return Success;
        }

        if (matches is Result<LookupResult>.Failure { PartialResult: { } partial } failure)
        {
            output.Write(partial.Text);

            return ReportError(failure.Error);
        }

        return ReportFailure(matches);
    }

    private int Map(List<string> arguments)
    {
        // Map projects to their declared dependencies
        var map = projectMapOrchestrator.Orchestrate(arguments);

        if (map is not Result<ProjectMapResult>.Success { Value: var result })
        {
            return ReportFailure(map);
        }

        foreach (var project in result.Projects)
        {
            var line = FormatProject(project);
            output.WriteLine(line);
        }

        output.WriteLine($"Projects: {result.Projects.Count} (declared references only)");

        return Success;
    }

    private string FormatProject(MappedProject project)
    {
        var references = project.ProjectReferences.Count == 0
            ? string.Empty
            : $" -> {string.Join(", ", project.ProjectReferences)}";
        var packages = project.PackageReferences.Count == 0
            ? string.Empty
            : $" | packages: {string.Join(", ", project.PackageReferences)}";

        return project.RelativePath + references + packages;
    }

    private int Focus(List<string> arguments)
    {
        // Find source excerpts that match the terms or task description
        var focus = focusOrchestrator.Orchestrate(arguments);

        if (focus is not Result<FocusResult>.Success { Value: var result })
        {
            return ReportFailure(focus);
        }

        return ReportFocus(result);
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

        return ReportError(failure.Error);
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);

        return Failure;
    }
}
