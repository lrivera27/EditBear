using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

public class ExtractEnumsRequest : IFileEditRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> EnumNames { get; set; } = [];
}
