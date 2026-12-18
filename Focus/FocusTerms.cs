using System.Text.RegularExpressions;

namespace EditBear.Focus;

internal class FocusTerms
{
    public const int MaximumCount = 8;
    public const int MaximumLength = 128;

    public List<string> Names { get; set; } = [];
    public List<string> Hints { get; set; } = [];

    public static FocusTerms? FromTask(TextReader input)
    {
        const int maximumTaskLength = 8192;
        var buffer = new char[maximumTaskLength + 1];
        var length = input.ReadBlock(buffer, 0, buffer.Length);
        if (length > maximumTaskLength)
        {
            return null;
        }

        // Use only words from the request, never options or paths supplied by its text
        var text = new string(buffer, 0, length);
        var words = Regex.Matches(text, @"[\p{L}_][\p{L}\p{Nd}_]*|-?[0-9]+");
        var candidates = words.Where(word => word.Length is >= 2 and <= MaximumLength).ToList();
        var symbols = candidates.Where(word => LooksLikeCode(text, word))
            .Select(word => word.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        const int minimumTerms = 3;
        const int maximumHints = 24;
        var limit = Math.Clamp(symbols.Count, minimumTerms, MaximumCount);
        var prose = candidates.Where(word => word.Length >= 5).Select(word => word.Value).ToList();
        var names = symbols.Concat(prose).Distinct(StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
        var hints = prose.Except(names, StringComparer.OrdinalIgnoreCase).Take(maximumHints).ToList();
        return new FocusTerms { Names = names, Hints = hints };
    }

    private static bool LooksLikeCode(string text, Match word)
    {
        var start = word.Index;
        var end = start + word.Length;
        var token = word.Value;
        return start > 0 && text[start - 1] is '.' or '@' or '`'
            || end < text.Length && text[end] is '(' or '<'
            || token.Skip(1).Any(char.IsUpper) || token.Contains('_') || token.StartsWith('-');
    }
}
