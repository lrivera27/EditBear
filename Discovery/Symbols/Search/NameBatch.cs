using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VB = Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Symbols;

internal class NameBatch
{
    private readonly LookupRequest request;
    private readonly NameClassifier classifier;
    private readonly Dictionary<string, LookupHits> results;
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
        results = names.ToDictionary(name => name, _ => new LookupHits());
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
            {
                continue;
            }

            var category = classifier.Classify(token);

            if (!MatchesCategory(request.Verb, category))
            {
                continue;
            }

            var hit = request.CountOnly ? null : classifier.Create(token, category, tree, request.Verb == "callers");

            foreach (var selector in selectors[token.ValueText])
            {
                Add(results[selector], hit);
            }
        }
    }

    private void Add(LookupHits hits, NameHit? hit)
    {
        hits.Count++;

        if (hit != null)
        {
            hits.Items.Add(hit);
        }
    }

    public SelectorReport Report(string selector, LookupFormatter formatter, string? readFailure)
    {
        var hits = results[selector];
        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits.Items, request.Verb == "callers");
        }

        if (readFailure == null)
        {
            formatter.WriteTotal(output, selector, hits.Count, null);
        }

        var error = readFailure == null ? null : $"Search incomplete. {readFailure}";

        return new SelectorReport { Text = output.ToString(), Error = error };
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
