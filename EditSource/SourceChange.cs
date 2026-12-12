using System.Globalization;

namespace EditBear.EditSource;

internal class SourceChange
{
    public EditOperation Operation { get; set; }
    public string Scope { get; set; } = string.Empty;
    public List<string> Properties { get; set; } = [];
    public string Find { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public int ExpectedMatches { get; set; } = 1;

    public static bool TryParseCount(string? value, out int count)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0;
    }

    public static EditOperation? ParseOperation(string name)
    {
        return name switch
        {
            "replace" => EditOperation.Replace,
            "before" => EditOperation.Before,
            "after" => EditOperation.After,
            _ => null,
        };
    }
}
