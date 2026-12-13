namespace EditBear.EditSource;

internal class MethodSelector
{
    private readonly string? _owner;
    private readonly string _method;
    private readonly string _signature;

    public MethodSelector(string selector)
    {
        var opening = selector.IndexOf('(');
        var target = opening < 0 ? selector : selector[..opening].TrimEnd();
        var separator = target.IndexOf('.');
        _owner = separator < 0 ? null : target[..separator];
        _method = target[(separator + 1)..];
        _signature = opening < 0 ? string.Empty : Normalize(selector[opening..]);
    }

    public bool MatchesName(string owner, string method)
    {
        return _method == method && (_owner is null || _owner == owner);
    }

    public bool HasSignature => _signature.Length > 0;

    public bool MatchesSignature(string signature)
    {
        return _signature == Normalize(signature);
    }

    private static string Normalize(string signature)
    {
        // Keep spaces within a type or modifier, such as "ref int"
        return string.Join(",", signature.Split(',', StringSplitOptions.TrimEntries));
    }
}
