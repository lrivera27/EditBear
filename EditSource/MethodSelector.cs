namespace EditBear.EditSource;

internal class MethodSelector
{
    private readonly string _signature;

    public string? Owner { get; }
    public string Method { get; }

    public MethodSelector(string selector)
    {
        var opening = selector.IndexOf('(');
        var target = opening < 0 ? selector : selector[..opening].TrimEnd();
        var separator = target.LastIndexOf('.');
        Owner = separator < 0 ? null : target[..separator];
        Method = target[(separator + 1)..];
        _signature = opening < 0 ? string.Empty : Normalize(selector[opening..]);
    }

    public bool MatchesName(string owner, string method)
    {
        return Method == method && (Owner is null || Owner == owner);
    }

    public bool HasSignature => _signature.Length > 0;

    public bool MatchesSignature(string signature)
    {
        return _signature == Normalize(signature);
    }

    private static string Normalize(string signature)
    {
        // Keep spaces within a type or modifier, such as "ref int"
        var parameters = signature.Split(',', StringSplitOptions.TrimEntries);
        return string.Join(",", parameters);
    }

    public static string Suggestions(IEnumerable<string> candidates)
    {
        var choices = candidates.Take(2).ToList();
        return choices switch
        {
            [var first, var second] when first != second => $" Try '{first}' or '{second}'.",
            [var only] => $" Try '{only}'.",
            _ => string.Empty,
        };
    }
}
