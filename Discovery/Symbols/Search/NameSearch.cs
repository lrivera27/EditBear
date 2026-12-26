using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

public class NameSearch(NameClassifier classifier, LookupFormatter formatter)
{
    public string Search(LookupScope scope, string selector)
    {
        var name = selector.TrimStart('@');
        var request = scope.Request;
        var hits = scope.Sources
            .SelectMany(tree => FindMatches(tree, name, request))
            .ToList();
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

        var tokens = tree
            .GetRoot()
            .DescendantTokens();

        foreach (var token in tokens)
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
