namespace EditBear.ExtractEnums;

public class ExtractEnumsRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> EnumNames { get; set; } = [];
}
