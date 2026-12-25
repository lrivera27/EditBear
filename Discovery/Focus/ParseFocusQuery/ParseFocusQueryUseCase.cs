using System.Text.RegularExpressions;

namespace EditBear.Discovery;

public class ParseFocusQueryUseCase
{
    public const int MaximumTaskLength = 8192;
    private const int MaximumCount = 8;
    private const int MaximumLength = 128;
    private const int MinimumTerms = 3;
    private const int MaximumHints = 24;

    public FocusTerms? Execute(List<string> terms, string? description)
    {
        if (description != null && terms.Count != 0)
        {
            return null;
        }

        if (description != null)
        {
            return ParseDescription(description);
        }

        var names = terms.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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

    private FocusTerms? ParseDescription(string text)
    {
        if (text.Length > MaximumTaskLength)
        {
            return null;
        }

        // Use only words from the request, never options or paths supplied by its text
        var words = Regex.Matches(text, @"[\p{L}_][\p{L}\p{Nd}_]*|-?[0-9]+");
        var candidates = words.Where(word => word.Length is >= 2 and <= MaximumLength).ToList();
        var symbols = candidates.Where(word => LooksLikeCode(text, word))
            .Select(word => word.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var limit = Math.Clamp(symbols.Count, MinimumTerms, MaximumCount);
        var prose = candidates.Where(word => word.Length >= 4 && !LooksLikeCode(text, word))
            .Select(word => ProseTerm(word.Value))
            .Where(term => term.Length > 0).ToList();
        var names = symbols.Concat(prose).Distinct(StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
        var hints = symbols.Concat(prose).Except(names, StringComparer.OrdinalIgnoreCase).Take(MaximumHints).ToList();
        var types = candidates.Select(word => GenericName(text, word)).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaximumCount).ToList();
        if (names.Count == 0)
        {
            return null;
        }

        return new FocusTerms { Names = names, Hints = hints, TypeNames = types, FromDescription = true };
    }

    private string ProseTerm(string word)
    {
        var term = word.ToLowerInvariant();
        if (term is "from" or "have" or "into" or "like" or "other" or "should" or "than"
            or "that" or "this" or "when" or "where" or "which" or "with" or "without")
        {
            return string.Empty;
        }

        if (term.Length > 5 && term.EndsWith("ies", StringComparison.Ordinal))
        {
            return term[..^3] + "y";
        }

        // Plurals and verbs often refer to a singular name embedded in an identifier
        return term.Length >= 5 && term.EndsWith('s') && !term.EndsWith("ss", StringComparison.Ordinal)
            ? term[..^1]
            : term;
    }

    private bool LooksLikeCode(string text, Match word)
    {
        var start = word.Index;
        var end = start + word.Length;
        var token = word.Value;
        return start > 0 && text[start - 1] is '.' or '@' or '`' or '['
            || end < text.Length && text[end] is '(' or '<'
            || token.Skip(1).Any(char.IsUpper) || token.Contains('_') || token.StartsWith('-')
            || char.IsUpper(token[0]) && start > 1 && text[start - 2] is not ('.' or '?' or '!');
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
}
