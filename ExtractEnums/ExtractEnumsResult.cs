namespace EditBear.ExtractEnums;

public class ExtractEnumsResult
{
    public List<string> FilePaths { get; set; } = [];
    public List<string> ChangedFilePaths { get; set; } = [];
    public string Error { get; set; } = string.Empty;
    public bool Succeeded => Error.Length == 0;
}
