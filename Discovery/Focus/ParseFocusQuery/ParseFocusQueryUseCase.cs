using System.Text.RegularExpressions;

namespace EditBear.Discovery;

public class ParseFocusQueryUseCase : IUseCase<FocusRequest, ParseFocusQueryResult>
{
    public const string Usage = "Usage: focus Name [more terms] [--root directory]. Use 1 to 8 short literals or pipe a short description to focus --task.";
    public const int MaximumTaskLength = 8192;
    private const int MaximumCount = 8;
    private const int MaximumLength = 128;
    private const int MinimumCandidateLength = 2;
    private const int MinimumProseLength = 4;
    private const int MinimumPluralLength = 5;
    private const int MinimumTerms = 3;
    private const int MaximumHints = 24;

    public Result<ParseFocusQueryResult> Execute(FocusRequest request)
    {
        // Reject a mixture of explicit terms and a task description
        if (request.Description != null && request.Terms.Count != 0)
        {
            return new Result<ParseFocusQueryResult>.Failure(Usage);
        }

        // Infer names from the task or validate the explicit search terms
        var terms = request.Description == null
            ? ParseExplicitTerms(request.Terms)
            : ParseDescription(request.Description);

        if (terms == null)
        {
            return new Result<ParseFocusQueryResult>.Failure(Usage);
        }

        // Keep the search rooted in the requested checkout
        var query = new ParseFocusQueryResult { Directory = request.Directory, Terms = terms };

        return new Result<ParseFocusQueryResult>.Success(query);
    }

    private FocusTerms? ParseDescription(string text)
    {
        if (text.Length > MaximumTaskLength)
        {
            return null;
        }

        var candidates = FindCandidates(text);
        var symbols = FindSymbols(text, candidates);
        var prose = FindProseTerms(text, candidates);
        var names = SelectNames(symbols, prose);

        if (names.Count == 0)
        {
            return null;
        }

        var hints = SelectHints(symbols, prose, names);
        var types = FindGenericTypes(text, candidates);

        return new FocusTerms
        {
            Names = names,
            Hints = hints,
            TypeNames = types,
            FromDescription = true
        };
    }

    private List<Match> FindCandidates(string text)
    {
        // Use only words from the request, never options or paths supplied by its text
        var words = Regex.Matches(text, @"[\p{L}_][\p{L}\p{Nd}_]*|-?[0-9]+");

        return words
            .Where(word => word.Length is >= MinimumCandidateLength and <= MaximumLength)
            .ToList();
    }

    private List<string> FindSymbols(string text, List<Match> candidates)
    {
        return candidates
            .Where(word => LooksLikeCode(text, word))
            .Select(word => word.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private bool LooksLikeCode(string text, Match word)
    {
        var start = word.Index;
        var end = start + word.Length;
        var token = word.Value;

        var followsCodeMarker = start > 0 && text[start - 1] is '.' or '@' or '`' or '[';

        if (followsCodeMarker)
        {
            return true;
        }

        var precedesArgumentList = end < text.Length && text[end] is '(' or '<';

        if (precedesArgumentList)
        {
            return true;
        }

        var looksLikeIdentifier = HasInternalCapital(token) || token.Contains('_');

        if (looksLikeIdentifier)
        {
            return true;
        }

        var isNegativeNumber = token.StartsWith('-');

        if (isNegativeNumber)
        {
            return true;
        }

        var isCapitalizedWithinSentence = char.IsUpper(token[0])
            && start > 1
            && text[start - 2] is not ('.' or '?' or '!');

        return isCapitalizedWithinSentence;
    }

    private bool HasInternalCapital(string token)
    {
        return token
            .Skip(1)
            .Any(char.IsUpper);
    }

    private List<string> FindProseTerms(string text, List<Match> candidates)
    {
        return candidates
            .Where(word => word.Length >= MinimumProseLength && !LooksLikeCode(text, word))
            .Select(word => ProseTerm(word.Value))
            .Where(term => term.Length > 0)
            .ToList();
    }

    private string ProseTerm(string word)
    {
        var term = word.ToLowerInvariant();

        if (term is "from" or "have" or "into" or "like" or "other" or "should" or "than"
            or "that" or "this" or "when" or "where" or "which" or "with" or "without")
        {
            return string.Empty;
        }

        if (term.Length > MinimumPluralLength && term.EndsWith("ies", StringComparison.Ordinal))
        {
            return term[..^3] + "y";
        }

        // Plurals and verbs often refer to a singular name embedded in an identifier
        return term.Length >= MinimumPluralLength && term.EndsWith('s') && !term.EndsWith("ss", StringComparison.Ordinal)
            ? term[..^1]
            : term;
    }

    private List<string> SelectNames(List<string> symbols, List<string> prose)
    {
        // Fill short symbol lists with prose, giving symbols priority
        var limit = Math.Clamp(symbols.Count, MinimumTerms, MaximumCount);

        return symbols
            .Concat(prose)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }

    private List<string> SelectHints(List<string> symbols, List<string> prose, List<string> names)
    {
        return symbols
            .Concat(prose)
            .Except(names, StringComparer.OrdinalIgnoreCase)
            .Take(MaximumHints)
            .ToList();
    }

    private List<string> FindGenericTypes(string text, List<Match> candidates)
    {
        return candidates
            .Select(word => GenericName(text, word))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumCount)
            .ToList();
    }

    private string? GenericName(string text, Match word)
    {
        var start = word.Index + word.Length;

        if (start >= text.Length || text[start] != '<')
        {
            return null;
        }

        // Retain nested type arguments such as Func<Item, Task<Item>> to distinguish overloads
        var depth = 1;
        var limit = Math.Min(text.Length, word.Index + MaximumLength);

        for (var index = start + 1; index < limit; index++)
        {
            var current = text[index];
            depth += current == '<' ? 1 : current == '>' ? -1 : 0;

            if (depth == 0)
            {
                var type = text[word.Index..(index + 1)];

                return Regex.Replace(type, @"\s+", string.Empty);
            }
        }

        return null;
    }

    private FocusTerms? ParseExplicitTerms(List<string> terms)
    {
        var names = terms
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count is < 1 or > MaximumCount || names.Any(InvalidTerm))
        {
            return null;
        }

        return new FocusTerms { Names = names };
    }

    private bool InvalidTerm(string term)
    {
        return string.IsNullOrWhiteSpace(term) || term.Length > MaximumLength
            || term.StartsWith("--", StringComparison.Ordinal) || term.Any(char.IsControl);
    }
}
