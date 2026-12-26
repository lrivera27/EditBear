using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

internal static class LookupSelectorExtensions
{
    public static string? ValidateQualifiedSelector(this string selector, bool countOnly)
    {
        if (!Regex.IsMatch(selector, @"^(@?[\p{L}_]\w*\.)+@?[\w*?]+(\([^()]*\))?$"))
        {
            return $"Supply a name or a qualified selector such as Store.Load(int). Invalid selector: {selector}";
        }

        var member = selector.Split('(')[0].Split('.')[^1];

        if (!countOnly && member.IndexOfAny(['*', '?']) >= 0)
        {
            return "Qualified patterns require --count.";
        }

        return null;
    }
}
