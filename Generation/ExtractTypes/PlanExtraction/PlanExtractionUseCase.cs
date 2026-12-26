using System.Text;
using EditBear.Writing;

namespace EditBear.Generation;

public class PlanExtractionUseCase(GenerationRules rules) : IUseCase<List<ExtractionSelection>, GenerationPlan>
{
    public Result<GenerationPlan> Execute(List<ExtractionSelection> selections)
    {
        // Verify each extracted declaration before removing it from its source
        var changes = new List<SourceChange>();
        var display = new List<string>();

        foreach (var selection in selections)
        {
            var remaining = RewriteSource(selection);
            var destinations = RenderDestinations(selection).ToList();
            changes.AddRange(destinations);
            changes.Add(remaining);

            // Keep the source first in successful reports and previews
            display.Add(remaining.Path);
            var paths = destinations.Select(file => file.Path);
            display.AddRange(paths);
        }

        // Preserve the original display order independently of the commit order
        var plan = new GenerationPlan { Changes = changes, DisplayOrder = display };

        return new Result<GenerationPlan>.Success(plan);
    }

    private SourceChange RewriteSource(ExtractionSelection selection)
    {
        var removed = selection.Targets.Sum(target => target.Span.Length);
        var remaining = new StringBuilder(selection.Text.Length - removed);
        var start = 0;

        foreach (var target in selection.Targets.OrderBy(item => item.Span.Start))
        {
            remaining.Append(selection.Text, start, target.Span.Start - start);
            start = target.Span.End;
        }

        remaining.Append(selection.Text, start, selection.Text.Length - start);

        return new SourceChange
        {
            Path = selection.Path,
            Original = selection.Text,
            Text = remaining.ToString(),
            RequiredFiles = ReusedDestinations(selection)
        };
    }

    private IEnumerable<SourceChange> RenderDestinations(ExtractionSelection selection)
    {
        var header = DestinationHeader(selection);

        foreach (var target in selection.Targets)
        {
            if (target.ExistingText != null)
                continue;

            yield return RenderDestination(selection, target, header);
        }
    }

    private string DestinationHeader(ExtractionSelection selection)
    {
        if (!selection.Enums)
            return selection.Header;

        var newline = rules.Newline(selection.Text);

        return selection.Header.TrimEnd() + newline + newline;
    }

    private SourceChange RenderDestination(ExtractionSelection selection, ExtractionTarget target, string header)
    {
        var declaration = selection.Text[target.Span.Start..target.Span.End];

        if (selection.Enums)
            declaration = declaration.TrimStart('\r', '\n');

        return new SourceChange
        {
            Path = target.Path,
            Text = header + declaration,
            EncodingSource = selection.Path
        };
    }

    private Dictionary<string, string> ReusedDestinations(ExtractionSelection selection)
    {
        var reused = new Dictionary<string, string>(SourcePaths.Comparer);

        foreach (var target in selection.Targets)
        {
            if (target.ExistingText is string text)
                reused.Add(target.Path, text);
        }

        return reused;
    }
}
