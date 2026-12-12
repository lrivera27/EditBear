namespace EditBear.EditSource;

internal class SourceChange
{
    public EditOperation Operation { get; set; }
    public string Find { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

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
