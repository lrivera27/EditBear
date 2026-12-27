using System.IO.Enumeration;
using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Inspect;

public class InspectionMemberMatcher
{
    private const int SuggestionLimit = 2;

    public Result<List<InspectionMember>> Select(IndexInspectionSourceResult index, string selector, bool overloads)
    {
        var basic = index.Root.Language == LanguageNames.VisualBasic;
        var matches = Match(index.Members, selector, basic);

        if (overloads || matches.Count == 1)
            return new Result<List<InspectionMember>>.Success(matches);

        var error = DescribeSelectionError(selector, matches, index.Members, basic);

        return new Result<List<InspectionMember>>.Failure(error);
    }

    private List<InspectionMember> Match(IReadOnlyList<InspectionMember> members, string selector, bool basic)
    {
        var comparison = basic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var open = selector.IndexOf('(');
        var target = open < 0 ? selector : selector[..open];
        var dot = target.LastIndexOf('.');
        var name = target[(dot + 1)..];
        var types = open < 0 ? null : Compact(selector[open..]);

        return members
            .Where(member => dot < 0 || member.Owner.Equals(target[..dot], comparison))
            .Where(member => FileSystemName.MatchesSimpleExpression(name, member.Name, basic))
            .Where(member => types == null || Compact(member.Parameters).Equals(types, comparison))
            .ToList();
    }

    private string Compact(string text)
    {
        var characters = text.Where(c => !char.IsWhiteSpace(c));

        return string.Concat(characters);
    }

    private string DescribeSelectionError(
        string selector,
        List<InspectionMember> matches,
        IReadOnlyList<InspectionMember> members,
        bool basic)
    {
        var name = selector.Split('(')[0];
        var candidates = matches.Count == 0 ? Match(members, name, basic) : matches;
        var options = candidates
            .Take(SuggestionLimit)
            .Select(member => $"'{member.Signature.TrimStart('.')}'");
        var hint = candidates.Count == 0
            ? "Try inspect with just the file path. Check inactive branches."
            : $"Try {string.Join(" or ", options)}";
        var reason = matches.Count == 0 ? "not found" : "ambiguous";

        return $"{selector} {reason}. {hint}";
    }
}
