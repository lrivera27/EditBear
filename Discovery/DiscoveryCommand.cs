using System.Diagnostics;
using EditBear.Discovery.Inspect;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommand(
    ParseInspectionUseCase parseInspection,
    InspectOrchestrator inspectOrchestrator,
    ParseDefinitionsArgumentsUseCase parseDefinitionsArguments,
    DefinitionsOrchestrator definitionsOrchestrator,
    SourceMatchFormatter sourceMatches,
    LookupOrchestrator lookupOrchestrator,
    DefinitionSourcesOrchestrator definitionSourcesOrchestrator,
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
        // Validate the entire batch before opening any source file
        var parsed = parseInspection.Execute(arguments);

        if (parsed is not Result<List<InspectionRequest>>.Success { Value: var requests })
            return ReportFailure(parsed);

        foreach (var request in requests)
        {
            if (requests.Count > 1)
                output.WriteLine(request.Path);

            // Complete each file and its selectors before starting the next request
            var result = inspectOrchestrator.Orchestrate(request);

            if (result is Result<InspectionResult>.Failure failure)
            {
                WriteInspection(failure.PartialResult);

                return ReportError($"{request.Path}: {failure.Error}");
            }

            if (result is Result<InspectionResult>.Success success)
                WriteInspection(success.Value);
        }

        return Success;
    }

    private void WriteInspection(InspectionResult? report)
    {
        if (report == null)
            return;

        foreach (var section in report.Sections)
        {
            var text = FormatInspection(section);
            output.WriteLine(text);
        }
    }

    private string FormatInspection(InspectionSection section)
    {
        var first = section.FirstLine;
        var last = section.LastLine;
        var range = first == last ? $"{first}" : $"{first}-{last}";

        return section.Kind switch
        {
            InspectionKind.Declaration => FormatDeclaration(section, range),
            InspectionKind.TopLevelStatements => $"{range} top-level statements",
            InspectionKind.Signature or InspectionKind.Comment => $"L{first} {section.Text}",
            InspectionKind.SignaturesOnly => "Showing signatures only.",
            InspectionKind.Source => section.Text,
            InspectionKind.Excerpt => $"L{first}-{last}{Environment.NewLine}{section.Text}",
            InspectionKind.MoreMatches => "More matches.",
            _ => throw new UnreachableException()
        };
    }

    private string FormatDeclaration(InspectionSection section, string range)
    {
        var indentation = new string(' ', section.Depth * 2);
        var header = section.Text
            .ReplaceLineEndings(" ")
            .Trim();

        return $"{indentation}{range} {header}";
    }

    private int Definitions(List<string> arguments)
    {
        // Parse the declaration names and search options
        var parsed = parseDefinitionsArguments.Execute(arguments);

        if (parsed is not Result<DefinitionsRequest>.Success { Value: var request })
            return ReportFailure(parsed);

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
            return ReportFailure(scan);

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
            return;

        WriteLocations(matches.Locations, showEachCall: false);
    }

    private void WriteLocations(List<SourceMatch> locations, bool showEachCall)
    {
        var lines = sourceMatches.Format(locations, showEachCall);

        foreach (var line in lines)
        {
            output.WriteLine(line);
        }
    }

    private int Lookup(List<string> arguments)
    {
        // Look up the requested names or symbols
        var matches = lookupOrchestrator.Orchestrate(arguments);

        if (matches is Result<LookupResult>.Failure { PartialResult: { } partial } failure)
        {
            WriteLookup(partial);

            return ReportError(failure.Error);
        }

        if (matches is not Result<LookupResult>.Success { Value: var result })
            return ReportFailure(matches);

        WriteLookup(result);

        return Success;
    }

    private void WriteLookup(LookupResult result)
    {
        foreach (var matches in result.Matches)
        {
            WriteLocations(matches.Hits, result.Callers);

            // Only bound searches can report verified totals after an incomplete scan
            if (matches.IsPartial && matches.MemberCount == null)
                continue;

            var total = FormatTotal(matches);
            output.WriteLine(total);
        }
    }

    private string FormatTotal(SelectorMatches matches)
    {
        var selector = matches.Selector;
        var label = matches.MemberCount == null ? "name candidates" : "bound references";

        if (matches.MemberCount is { } count && selector.IndexOfAny(['*', '?']) >= 0)
            label += $" across {count} members";

        return $"{selector} {label}: {matches.Count}";
    }

    private int Definition(List<string> arguments)
    {
        // Select the checkout or the explicitly referenced projects
        var sources = definitionSourcesOrchestrator.Orchestrate(arguments);

        // Bind the identifier at the requested position
        var definition = definitionOrchestrator.Orchestrate(sources);

        if (definition is not Result<DefinitionResult>.Success { Value: var result })
            return ReportFailure(definition);

        if (result.Location is not { } location)
        {
            output.Write($"Metadata {result.Symbol} (no source location)");

            return Success;
        }

        var start = location.StartLinePosition;
        output.Write($"Definition {location.Path}:{start.Line + 1}:{start.Character + 1}  {result.Symbol}");

        return Success;
    }

    private int Map(List<string> arguments)
    {
        // Map projects to their declared dependencies
        var map = projectMapOrchestrator.Orchestrate(arguments);

        if (map is not Result<ProjectMapResult>.Success { Value: var result })
            return ReportFailure(map);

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
            return ReportFailure(focus);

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
            return ReportError("No matching source. Try a shorter fragment of an existing name.");

        var shown = new HashSet<string>();

        foreach (var match in result.Matches)
        {
            var context = shown.Add(match.Path) ? FormatTestContext(match) : string.Empty;
            output.WriteLine($"{match.Path}:{match.FirstLine}{context}");
            output.WriteLine(match.Text);
        }

        return Success;
    }

    private string FormatTestContext(FocusExcerpt match)
    {
        if (match.TestType == null)
            return string.Empty;

        var names = string.Join(", ", match.Imports);

        return names.Length == 0 ? $" [{match.TestType}]" : $" [{match.TestType} | {names}]";
    }

    private int ReportFailure<T>(Result<T> outcome) where T : notnull
    {
        if (outcome is not Result<T>.Failure failure)
            throw new UnreachableException();

        return ReportError(failure.Error);
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);

        return Failure;
    }
}
