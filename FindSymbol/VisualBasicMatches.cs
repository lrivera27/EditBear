using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.FindSymbol;

internal static class VisualBasicMatches
{
    // Read-only hints for single-line VB declarations and calls, never edit boundaries
    private static readonly Regex Tokens = new(
        @"""(?:""""|[^""])*""|'[^\r\n]*|\bREM\b.*|\[?\w+\]?|\S",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static IEnumerable<SymbolMatch> Find(string source, string name)
    {
        if (!source.Contains(name, StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        var member = string.Empty;
        foreach (var line in SourceText.From(source).Lines)
        {
            var text = line.ToString();
            if (!text.Contains(name, StringComparison.OrdinalIgnoreCase)
                && !text.Contains("Sub", StringComparison.OrdinalIgnoreCase)
                && !text.Contains("Function", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var tokens = Tokens.Matches(text);
            for (var index = 0; index < tokens.Count; index++)
            {
                var previous = index == 0 ? string.Empty : tokens[index - 1].Value.ToUpperInvariant();
                var word = tokens[index].Value.Trim('[', ']');
                var isMethod = previous is "SUB" or "FUNCTION";
                if (isMethod && word.Length > 0 && (char.IsLetter(word[0]) || word[0] == '_'))
                {
                    member = word;
                }
                else if (previous == "END" && word.ToUpperInvariant() is "SUB" or "FUNCTION")
                {
                    member = string.Empty;
                }

                if (!word.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var declaration = isMethod || previous is "CLASS" or "MODULE" or "INTERFACE" or "STRUCTURE"
                    or "ENUM" or "PROPERTY" or "EVENT" or "DIM" or "CONST";
                var call = previous == "CALL" || index + 1 < tokens.Count && tokens[index + 1].Value == "(";
                yield return new SymbolMatch
                {
                    Kind = declaration ? MatchKind.Definition : call ? MatchKind.Call : MatchKind.Use,
                    Line = line,
                    Member = declaration ? string.Empty : member,
                };
            }
        }
    }
}
