using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class SearchUseCase : IUseCase<LookupScope, LookupResult>
{
    private const int MinimumGroup = 3;
    private const int MaximumGroup = 64;

    public Result<LookupResult> Execute(LookupScope scope)
    {
        var request = scope.Request;
        var output = new StringBuilder();
        var binding = new SymbolBinding();
        var classifier = new NameClassifier(binding);
        var bound = scope is CompileScopeResult compiled ? new BoundLookup(compiled.Compilation, binding) : null;
        var results = new Dictionary<string, Result<LookupResult>>();
        foreach (var selector in request.Selectors)
        {
            if (!results.TryGetValue(selector, out var report))
            {
                report = Search(request, selector, scope, classifier, bound);
                results.Add(selector, report);
            }

            if (report is Result<LookupResult>.Failure failure)
            {
                output.Append(failure.PartialOutput);
                var partialOutput = output.ToString();

                return new Result<LookupResult>.Failure(failure.Error, partialOutput);
            }

            var match = ((Result<LookupResult>.Success)report).Value;
            output.Append(match.Text);
        }

        var result = new LookupResult { Text = output.ToString() };

        return new Result<LookupResult>.Success(result);
    }

    private Result<LookupResult> Search(
        LookupRequest request,
        string selector,
        LookupScope scope,
        NameClassifier classifier,
        BoundLookup? bound)
    {
        var hits = new List<NameHit>();
        var qualified = selector.Contains('.');
        var output = new StringBuilder();
        var failure = qualified && bound != null
            ? bound.Search(request, selector, scope, classifier, hits)
            : FindNames(request, selector, scope, classifier, hits);
        if (!request.CountOnly)
        {
            WriteHits(output, hits, request.Verb == "callers");
        }

        if (failure != null && (!qualified || failure.StartsWith("Ambiguous", StringComparison.Ordinal)))
        {
            return Report(output, failure);
        }

        var label = qualified ? "bound references" : "name candidates";
        if (qualified && bound != null && selector.IndexOfAny(['*', '?']) >= 0)
        {
            label += $" across {bound.MemberCount} members";
        }

        output.AppendLine($"{selector} {label}: {hits.Count}");
        return Report(output, failure);
    }

    private Result<LookupResult> Report(StringBuilder output, string? failure)
    {
        var text = output.ToString();

        if (failure != null)
        {
            return new Result<LookupResult>.Failure(failure, text);
        }

        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
    }

    private string? FindNames(
        LookupRequest request,
        string selector,
        LookupScope scope,
        NameClassifier classifier,
        List<NameHit> hits)
    {
        var name = selector.TrimStart('@');
        foreach (var tree in scope.Sources)
        {
            var vb = tree is VB.VisualBasicSyntaxTree;
            var comparison = vb ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var kind = vb ? (int)VB.SyntaxKind.IdentifierToken : (int)SyntaxKind.IdentifierToken;
            foreach (var token in tree.GetRoot().DescendantTokens())
            {
                if (token.RawKind != kind || !token.ValueText.Equals(name, comparison))
                {
                    continue;
                }

                var category = classifier.Classify(token);
                if (request.Verb == "callers" && category != "Call" ||
                    request.Verb == "definitions" && category != "Definition" ||
                    request.Verb == "references" && category == "Definition")
                {
                    continue;
                }

                var hit = classifier.Create(token, category, tree, request.Verb == "callers" && !request.CountOnly);
                hits.Add(hit);
            }
        }

        return scope.ReadFailure == null ? null : $"Search incomplete. {scope.ReadFailure}";
    }

    private void WriteHits(StringBuilder output, List<NameHit> hits, bool callers)
    {
        NameHit? previous = null;
        for (var start = 0; start < hits.Count;)
        {
            var first = hits[start];
            var end = start + 1;
            while (!callers && end < hits.Count && end - start < MaximumGroup
                && hits[end].Kind == first.Kind && hits[end].Caller == first.Caller)
            {
                end++;
            }

            var context = first.Caller == null ? string.Empty : $" in {first.Caller}";
            if (end - start < MinimumGroup)
            {
                foreach (var hit in hits[start..end])
                {
                    var same = previous?.File == hit.File;
                    var prefix = same ? $"  {hit.Kind} " : $"{hit.Kind} {hit.File}:";
                    var repeated = same && previous?.Caller == hit.Caller && previous?.Snippet == hit.Snippet;
                    var snippet = repeated || hit.Snippet == null ? string.Empty : $"  {hit.Snippet}";
                    output.AppendLine($"{prefix}{hit.Line}{context}{snippet}");
                    previous = hit;
                }

                start = end;
                continue;
            }

            var group = hits[start..end];
            if (first.File == group[^1].File)
            {
                var prefix = previous?.File == first.File ? $"  {first.Kind} " : $"{first.Kind} {first.File}:";
                var numbers = group.Select(hit => hit.Line);
                output.AppendLine($"{prefix}{string.Join(',', numbers)}{context}");
            }
            else
            {
                output.AppendLine($"{first.Kind}{context}");
                foreach (var file in group.GroupBy(hit => hit.File))
                {
                    var numbers = file.Select(hit => hit.Line);
                    output.AppendLine($" {file.Key}:{string.Join(',', numbers)}");
                }
            }

            previous = group[^1];
            start = end;
        }
    }
}
