using System.IO.Enumeration;

namespace EditBear.Editing;

public class MethodSelection
{
    public string? Error { get; }
    public List<MethodTarget> Targets { get; } = [];

    public MethodSelection(EditSource source, EditOperation operation, int index)
    {
        var selector = operation.Selector;
        if (selector == null)
        {
            return;
        }

        var comparison = source.Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var parts = selector.Split('(', 2);
        var name = parts[0].Trim().Split('.');
        var candidates = source.Methods.Where(m =>
            (name.Length == 1 || name.Length == 2 && m.Owner.Equals(name[0], comparison))
            && FileSystemName.MatchesSimpleExpression(name[^1], m.Name, source.Basic)).ToList();
        Targets = candidates.Where(m => parts.Length == 1 ||
            (m.Parameters + ")").Replace(" ", "").Equals(parts[1].Replace(" ", ""), comparison)).ToList();
        if (source.Basic && name.Length == 1 && Targets.Any(target => target.Body != null))
        {
            Targets = Targets.Where(target => target.Body != null).ToList();
        }

        if (Targets.Count == 0 || !operation.Pattern && Targets.Count > 1)
        {
            var reason = Targets.Count > 1 ? "Method selector is ambiguous" : operation.Pattern ? "No methods matched" : "Could not find method";
            var choices = candidates.Select(m => $"'{m.Signature}'").Distinct().Take(2);
            var suggestion = candidates.Count == 0 ? "inspect with just the file path" : string.Join(" or ", choices);
            Error = $"{reason} '{selector}'. Try {suggestion}.";
            return;
        }

        var expected = operation.Expected(operation.MethodCounts, index);
        if (expected != null && expected != Targets.Count)
        {
            Error = $"Expected {expected} methods for '{selector}' but found {Targets.Count}.";
            return;
        }

        if (operation.Option != "--replace-comment" && Targets.Any(m => m.Body == null))
        {
            Error = $"Method '{selector}' has no body.";
        }
    }
}
