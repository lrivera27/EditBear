using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

internal class NameBatch
{
    private readonly LookupRequest request;
    private readonly NameClassifier classifier;
    private readonly Dictionary<string, SelectorMatches> results;
    private readonly ILookup<string, string> exact;
    private readonly ILookup<string, string> folded;

    public NameBatch(LookupRequest request, NameClassifier classifier)
    {
        this.request = request;
        this.classifier = classifier;
        var names = request.Selectors
            .Where(name => !name.Contains('.'))
            .Distinct()
            .ToList();
        results = names.ToDictionary(name => name, name => new SelectorMatches { Selector = name });
        exact = names.ToLookup(name => name.TrimStart('@'), StringComparer.Ordinal);
        folded = names.ToLookup(name => name.TrimStart('@'), StringComparer.OrdinalIgnoreCase);
    }

    public void Scan(SyntaxTree tree)
    {
        var vb = tree is VB.VisualBasicSyntaxTree;
        var selectors = vb ? folded : exact;
        var kind = vb ? (int)VB.SyntaxKind.IdentifierToken : (int)SyntaxKind.IdentifierToken;

        var tokens = tree
            .GetRoot()
            .DescendantTokens();

        foreach (var token in tokens)
        {
            if (token.RawKind != kind || !selectors.Contains(token.ValueText))
                continue;

            var category = classifier.Classify(token);

            if (!MatchesCategory(request.Verb, category))
                continue;

            var hit = request.CountOnly ? null : classifier.Create(token, category, tree, request.Verb == "callers");

            foreach (var selector in selectors[token.ValueText])
            {
                var matches = results[selector];
                matches.Count++;

                if (hit != null)
                    matches.Hits.Add(hit);
            }
        }
    }

    public SelectorMatches MatchesFor(string selector)
    {
        return results[selector];
    }

    public SelectorMatches PartialMatchesFor(string selector)
    {
        var matches = results[selector];

        return new SelectorMatches
        {
            Selector = selector,
            Count = matches.Count,
            Hits = matches.Hits,
            IsPartial = true
        };
    }

    private bool MatchesCategory(string verb, string category)
    {
        return verb switch
        {
            "callers" => category == "Call",
            "references" => category != "Definition",
            _ => true
        };
    }
}
