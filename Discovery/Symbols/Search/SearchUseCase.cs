using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class SearchUseCase(
    SymbolBinding binding,
    NameClassifier classifier,
    LookupFormatter formatter) : IUseCase<LookupScope, LookupResult>
{
    public Result<LookupResult> Execute(LookupScope scope)
    {
        var output = new StringBuilder();
        var bound = scope is CompileScopeResult compiled ? new BoundLookup(compiled.Compilation, binding) : null;
        var reports = new Dictionary<string, SelectorReport>();

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = Search(selector, scope, bound);
                reports.Add(selector, report);
            }

            output.Append(report.Text);

            if (report.Error != null)
            {
                var partialOutput = output.ToString();

                return new Result<LookupResult>.Failure(report.Error, partialOutput);
            }
        }

        var result = new LookupResult { Text = output.ToString() };

        return new Result<LookupResult>.Success(result);
    }

    private SelectorReport Search(
        string selector,
        LookupScope scope,
        BoundLookup? bound)
    {
        var request = scope.Request;
        var hits = new List<NameHit>();
        var qualified = selector.Contains('.');
        var error = qualified && bound != null
            ? bound.Search(request, selector, scope, classifier, hits)
            : FindNames(selector, scope, hits);

        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits, request.Verb == "callers");
        }

        var showTotal = error == null || qualified && !error.StartsWith("Ambiguous", StringComparison.Ordinal);

        if (showTotal)
        {
            formatter.WriteTotal(output, selector, hits.Count, bound?.MemberCount);
        }

        return new SelectorReport { Text = output.ToString(), Error = error };
    }

    private string? FindNames(
        string selector,
        LookupScope scope,
        List<NameHit> hits)
    {
        var name = selector.TrimStart('@');

        foreach (var tree in scope.Sources)
        {
            FindInSource(tree, name, scope.Request, hits);
        }

        return scope.ReadFailure == null ? null : $"Search incomplete. {scope.ReadFailure}";
    }

    private void FindInSource(
        SyntaxTree tree,
        string name,
        LookupRequest request,
        List<NameHit> hits)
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

            if (!MatchesCategory(request.Verb, category))
            {
                continue;
            }

            var hit = classifier.Create(token, category, tree, request.Verb == "callers" && !request.CountOnly);
            hits.Add(hit);
        }
    }

    private bool MatchesCategory(string verb, string category)
    {
        return verb switch
        {
            "callers" => category == "Call",
            "definitions" => category == "Definition",
            "references" => category != "Definition",
            _ => true
        };
    }
}
