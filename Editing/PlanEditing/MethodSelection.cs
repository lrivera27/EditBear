using System.IO.Enumeration;

namespace EditBear.Editing;

public class MethodSelection(EditSource source, bool indexNames = false)
{
    private ILookup<string, MethodTarget>? methodsByName;

    public Result<List<MethodTarget>> Select(EditOperation operation, int index)
    {
        var selector = operation.Selector;

        if (selector == null)
            return new Result<List<MethodTarget>>.Success([]);

        var comments = operation.Option == "--replace-comment";
        var directivesUnsupported = source.Basic || source.Conditional || operation.Option is "--extract" or "--extract-lines";

        if (!comments && source.Directives.Count != 0 && directivesUnsupported)
            return new Result<List<MethodTarget>>.Failure("Cannot safely edit with preprocessor directives.");

        if (!comments && source.SyntaxError != null)
            return new Result<List<MethodTarget>>.Failure($"syntax error: {source.SyntaxError}");

        if (operation.Pattern && operation.Option == "--body")
            return new Result<List<MethodTarget>>.Failure("Could not find exact method for --body.");

        var comparison = source.Basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var parts = selector.Split('(', 2);
        var name = parts[0]
            .Trim()
            .Split('.');
        var methods = Candidates(name[^1], operation.Pattern);
        var candidates = methods
            .Where(method =>
            {
                var owner = name.Length == 1 || name.Length == 2 && method.Owner.Equals(name[0], comparison);

                return owner && FileSystemName.MatchesSimpleExpression(name[^1], method.Name, source.Basic);
            })
            .ToList();
        var parameters = parts.Length == 1 ? null : parts[1].Replace(" ", "");
        var targets = candidates
            .Where(method => parameters == null ||
                (method.Parameters + ")")
                    .Replace(" ", "")
                    .Equals(parameters, comparison))
            .ToList();

        if (source.Basic && name.Length == 1 && targets.Any(target => target.Body != null))
        {
            targets = targets
                .Where(target => target.Body != null)
                .ToList();
        }

        var ambiguous = !operation.Pattern && targets.Count > 1;

        if (targets.Count == 0 || ambiguous)
        {
            var reason = ambiguous ? "Method selector is ambiguous" : operation.Pattern ? "No methods matched" : "Could not find method";
            var choices = candidates
                .Select(method => $"'{method.Signature}'")
                .Distinct()
                .Take(2);
            var suggestion = candidates.Count == 0 ? "inspect with just the file path" : string.Join(" or ", choices);

            return new Result<List<MethodTarget>>.Failure($"{reason} '{selector}'. Try {suggestion}.");
        }

        var expected = operation.ExpectedMethods(index);

        if (expected != null && expected != targets.Count)
            return new Result<List<MethodTarget>>.Failure($"Expected {expected} methods for '{selector}' but found {targets.Count}.");

        if (!comments && targets.Any(method => method.Body == null))
            return new Result<List<MethodTarget>>.Failure($"Method '{selector}' has no body.");

        return new Result<List<MethodTarget>>.Success(targets);
    }

    private IEnumerable<MethodTarget> Candidates(string name, bool pattern)
    {
        if (!indexNames || pattern)
            return source.Methods;

        var comparer = source.Basic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        methodsByName ??= source.Methods.ToLookup(method => method.Name, comparer);

        return methodsByName[name];
    }
}
