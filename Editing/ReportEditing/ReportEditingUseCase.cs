using EditBear.Writing;

namespace EditBear.Editing;

public class ReportEditingUseCase
{
    private readonly ChangeReport report = new();

    public void Execute(
        TextWriter output,
        EditingRequest request,
        List<SourceChange> changes,
        bool summary,
        TimeSpan elapsed,
        List<WriteOutcome>? failures = null)
    {
        if (failures != null)
        {
            foreach (var item in failures)
            {
                var path = Relative(item.Path);
                var status = item.Error == null ? "Verified" : item.Replaced ? "Unverified" : "Write failed";
                var line = Detail(request, path, status);
                output.WriteLine(line);
            }

            return;
        }

        var paths = changes.Select(c => Relative(c.Path)).ToList();
        var messages = Messages(request, changes);
        var lines = Paths(request, paths, summary, messages);
        foreach (var line in messages.Concat(lines))
        {
            output.WriteLine(line);
        }

        if (!request.Apply)
        {
            return;
        }

        if (!request.Details && !summary)
        {
            var plural = changes.Count == 1 ? "" : "s";
            output.WriteLine($"Verified {changes.Count} written file{plural} against the plan.");
        }

        if (summary)
        {
            var summaryText = new EditSummary();
            var action = summaryText.Describe(request);
            var receipt = report.Summary(action, changes.Count, elapsed);
            output.WriteLine(receipt);
        }
    }

    private string Relative(string path) => Path.GetRelativePath(Environment.CurrentDirectory, path);

    private List<string> Messages(EditingRequest request, List<SourceChange> changes)
    {
        if (request.Details || request.Messages.Count != changes.Count || changes.Count < 3)
        {
            return request.Messages;
        }

        var patterns = request.Messages.Select((m, i) => m.StartsWith(changes[i].Path + " matched ") ? m[changes[i].Path.Length..] : "").Distinct().ToList();
        return patterns.Count == 1 && patterns[0] != "" ? ["Each file" + patterns[0]] : request.Messages;
    }

    private List<string> Paths(EditingRequest request, List<string> paths, bool summary, List<string> messages)
    {
        if (request.Details)
        {
            return Details(request, paths);
        }

        if (!request.Compact)
        {
            return SummaryPaths(request, paths, summary);
        }

        return PreviewPaths(request, paths, messages);
    }

    private List<string> SummaryPaths(EditingRequest request, List<string> paths, bool summary)
    {
        var combined = report.Paths(paths, !request.Apply, summary && request.Apply);
        if (!summary || !request.Apply || request.Groups.Count == 1 || request.Groups.Sum(g => g.Paths.Count) != paths.Count)
        {
            return combined;
        }

        var separate = request.Groups.SelectMany(g =>
        {
            var groupPaths = g.Paths.Select(Relative).ToList();
            return report.Paths(groupPaths, false, true);
        }).ToList();
        return separate.Sum(l => l.Length) < combined.Sum(l => l.Length) ? separate : combined;
    }

    private List<string> PreviewPaths(EditingRequest request, List<string> paths, List<string> messages)
    {
        var operations = request.Groups.SelectMany(g => g.Operations);
        var expanded = operations.Any(o => o.Counts.Count > 1 || o.MethodCounts.Count > 1 || o.Option == "--replace-total"
            || o.Pattern && request.Groups.Count > 1) || request.Groups.Sum(g => g.Paths.Count) > paths.Count
            || messages.Any(m => m.Contains(" matched ") && !m.StartsWith("Each file "));
        if (expanded)
        {
            return report.Paths(paths, true, false);
        }

        var result = new List<string>();
        foreach (var group in request.Groups)
        {
            var selected = group.Paths.Select(Relative).ToList();
            var lines = report.Paths(selected, true, true);
            if (lines.Count == selected.Count && !lines.Any(l => l.StartsWith("  ")))
            {
                return report.Paths(paths, true, false);
            }

            if (request.Groups.Count > 1)
            {
                lines[0] = $"Group {request.Groups.IndexOf(group) + 1}. " + lines[0];
            }

            result.AddRange(lines);
        }

        result.Add($"Previewed {paths.Count} files.");
        return result;
    }

    private List<string> Details(EditingRequest request, List<string> paths)
    {
        var status = request.Apply ? "Verified" : "Would change";
        return paths.Select(path => Detail(request, path, status)).ToList();
    }

    private string Detail(EditingRequest request, string path, string status)
    {
        var groups = request.Groups.Where(g => g.Paths.Any(p => Relative(p).Equals(path, StringComparison.OrdinalIgnoreCase))).ToList();
        var total = groups.Sum(g => g.Operations.Count);
        var numbers = groups.Select(g => request.Groups.IndexOf(g) + 1);
        var operation = total == 1 ? "change" : "changes";
        var origin = groups.Count == 1 ? "group" : "groups";
        return $"{status} {path} ({total} {operation} from {origin} {string.Join(", ", numbers)})";
    }
}
