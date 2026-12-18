using System.Globalization;

namespace EditBear.EditSource;

internal class SourceChange
{
    public bool RequiresCSharpModel => Operation is EditOperation.Rename or EditOperation.ExtractLines;
    public int? DependencyPosition { get; set; }
    public EditOperation Operation { get; set; }
    public int GroupNumber { get; set; }
    public MethodSelector? Selector { get; set; }
    public string Scope => Selector?.Text ?? string.Empty;
    public bool HasPattern => Selector?.HasPattern == true;
    public int? ExpectedMethods { get; set; }
    public List<string> MatchedMethods { get; set; } = [];
    public List<string> Properties { get; set; } = [];
    public string Find { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public int ExpectedMatches { get; set; } = 1;
    public ReplacementTotal? Total { get; set; }
    public int MatchedCount { get; set; }
    public IReadOnlyList<int> FileCounts { get; set; } = [];

    public string ChangeLabel(int index)
    {
        var group = GroupNumber > 0 ? $"Group {GroupNumber}. " : string.Empty;
        return $"{group}Change {index + 1}";
    }

    public SourceChange ForFile(int index)
    {
        if (FileCounts.Count == 0 && !HasPattern && Total == null)
        {
            return this;
        }

        // Collect pattern matches and replacement totals separately for each file
        var change = (SourceChange)MemberwiseClone();
        if (FileCounts.Count > 0)
        {
            change.ExpectedMatches = FileCounts[index];
        }

        return change;
    }

    public static int? ParseCount(string? value)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0
            ? count
            : null;
    }

    public static EditOperation? ParseOperation(string name)
    {
        return name switch
        {
            "replace" => EditOperation.Replace,
            "replace-comment" => EditOperation.ReplaceComment,
            "before" => EditOperation.Before,
            "after" => EditOperation.After,
            _ => null,
        };
    }
}
