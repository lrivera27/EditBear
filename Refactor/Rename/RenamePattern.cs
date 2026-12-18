using EditBear.EditSource;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactor;

internal class RenamePattern
{
    public int? ExpectedMembers { get; }
    private readonly int _captureStart;
    private readonly int _suffixLength;
    private readonly string _replacement;

    private RenamePattern(MethodSelector selector, string replacement, int? expectedMembers)
    {
        ExpectedMembers = expectedMembers;
        _captureStart = selector.Method.IndexOf('*');
        _suffixLength = selector.Method.Length - _captureStart - 1;
        _replacement = replacement;
    }

    public static RenamePattern? Parse(MethodSelector selector, string replacement, int? expectedMembers)
    {
        if (string.IsNullOrEmpty(selector.Owner) || !HasOneCapture(selector.Method) || !HasOneCapture(replacement))
        {
            return null;
        }

        return new RenamePattern(selector, replacement, expectedMembers);
    }

    private static bool HasOneCapture(string pattern)
    {
        var star = pattern.IndexOf('*');
        var identifier = pattern.Replace('*', '_');
        return star >= 0 && star == pattern.LastIndexOf('*') && SyntaxFacts.IsValidIdentifier(identifier);
    }

    public string Replace(string name)
    {
        var capture = name[_captureStart..^_suffixLength];
        return _replacement.Replace("*", capture, StringComparison.Ordinal);
    }
}
