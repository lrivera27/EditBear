using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class SearchUseCaseV2(NameClassifier classifier, LookupFormatter formatter)
    : IUseCase<ReadScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(ReadScopeResult scope)
    {
        var request = scope.Request;

        if (request.Selectors.Count == 0)
        {
            return new Result<LookupResult>.Failure("Expected at least one name.");
        }

        // Stop at the first incomplete name and omit its total
        if (scope.ReadFailure != null)
        {
            var partial = request.CountOnly ? string.Empty : SearchName(scope, request.Selectors[0]);

            return new Result<LookupResult>.Failure($"Search incomplete. {scope.ReadFailure}", partial);
        }

        // Search each distinct name once and keep the requested output order
        var text = BuildReport(scope);
        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
    }

    private string BuildReport(ReadScopeResult scope)
    {
        var output = new StringBuilder();
        var reports = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = SearchName(scope, selector);
                reports.Add(selector, report);
            }

            output.Append(report);
        }

        return output.ToString();
    }

    private string SearchName(ReadScopeResult scope, string selector)
    {
        var name = selector.TrimStart('@');
        var request = scope.Request;
        var hits = scope.Sources.SelectMany(tree => FindMatches(tree, name, request)).ToList();
        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits, request.Verb == "callers");
        }

        if (scope.ReadFailure == null)
        {
            formatter.WriteTotal(output, selector, hits.Count, null);
        }

        return output.ToString();
    }

    private IEnumerable<NameHit> FindMatches(SyntaxTree tree, string name, LookupRequest request)
    {
        var visualBasic = tree is VB.VisualBasicSyntaxTree;
        var comparison = visualBasic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var showSnippet = request.Verb == "callers" && !request.CountOnly;

        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            var identifier = visualBasic
                ? token.IsKind(VB.SyntaxKind.IdentifierToken)
                : token.IsKind(SyntaxKind.IdentifierToken);

            if (!identifier || !token.ValueText.Equals(name, comparison))
            {
                continue;
            }

            var category = classifier.Classify(token);

            if (MatchesVerb(request.Verb, category))
            {
                yield return classifier.Create(token, category, tree, showSnippet);
            }
        }
    }

    private bool MatchesVerb(string verb, string category)
    {
        return verb switch
        {
            "callers" => category == "Call",
            "references" => category != "Definition",
            "find" => true,
            _ => false
        };
    }
}
