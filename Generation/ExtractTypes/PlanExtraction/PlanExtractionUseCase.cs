using System.Text;
using EditBear.Writing;

namespace EditBear.Generation;

public class PlanExtractionUseCase(GenerationRules rules) : IUseCase<List<ExtractionSelection>, GenerationPlan>
{
    public Result<GenerationPlan> Execute(List<ExtractionSelection> selections)
    {
        // Keep each changed source immediately before its new files in request order
        var changes = new List<SourceChange>();

        foreach (var selection in selections)
        {
            var remaining = RewriteSource(selection);
            changes.Add(remaining);
            var destinations = RenderDestinations(selection);
            changes.AddRange(destinations);
        }

        // Retain identical destinations for verification without writing them again
        var reused = ReusedDestinations(selections);
        var plan = new GenerationPlan { Changes = changes, Reused = reused };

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
            Text = remaining.ToString()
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

    private Dictionary<string, string> ReusedDestinations(List<ExtractionSelection> selections)
    {
        var reused = new Dictionary<string, string>(SourcePaths.Comparer);
        var targets = selections.SelectMany(selection => selection.Targets);

        foreach (var target in targets)
        {
            if (target.ExistingText is string text)
                reused.Add(target.Path, text);
        }

        return reused;
    }
}
